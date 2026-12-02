using System;
using System.Collections.Generic;
using UnityEngine;
using MixedInitiativePCG.Data;

namespace MixedInitiativePCG.Evaluation
{
    /// <summary>
    /// Evaluador cuantitativo para niveles de Plataformas 2D con 3 heurísticas normalizadas [0, 1]:
    ///   H1: Jugabilidad y Accesibilidad (BFS con cinemática de salto/caída de izq. a der.).
    ///   H2: Desafío y Verticalidad (variación de alturas/plataformas + densidad/colocación válida de peligros).
    ///   H3: Balance de Terreno y Recompensas (proporciones de espacio/terreno + coleccionables alcanzables).
    /// </summary>
    public static class PlatformerHeuristics
    {
        public static HeuristicReport Evaluate(MapGrid grid, PlatformerTilePalette palette, HeuristicWeights weights)
        {
            var report = new HeuristicReport();
            if (grid == null || palette == null) return report;
            weights ??= new HeuristicWeights();

            int w = grid.Width;
            int h = grid.Height;
            int totalCells = w * h;

            // Clasificación semántica en caché local
            var cats = new TileCategory[w, h];
            int airCount = 0;
            int solidOrPlatCount = 0;
            int hazardCount = 0;
            int collectibleCount = 0;
            int floatingHazards = 0;
            int unfairEdgeHazards = 0;

            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++)
                {
                    TileCategory c = palette.GetCategory(grid.GetCell(x, y));
                    cats[x, y] = c;

                    switch (c)
                    {
                        case TileCategory.Air:
                        case TileCategory.Decoration:
                            airCount++;
                            break;
                        case TileCategory.Solid:
                        case TileCategory.Platform:
                            solidOrPlatCount++;
                            break;
                        case TileCategory.Hazard:
                            hazardCount++;
                            // Penalizar pinchos flotando en el aire sin soporte debajo
                            if (y > 0 && cats[x, y - 1] != TileCategory.Solid && cats[x, y - 1] != TileCategory.Platform && cats[x, y - 1] != TileCategory.Hazard)
                                floatingHazards++;
                            // Penalizar peligros en columna inicial (spawn injusto)
                            if (x <= 1)
                                unfairEdgeHazards++;
                            break;
                        case TileCategory.Collectible:
                            collectibleCount++;
                            airCount++; // El espacio con moneda sigue siendo transitable
                            break;
                    }
                }
            }

            // Identificar celdas "pisables" (espacio transitable justo encima de Solid o Platform)
            bool[,] standable = new bool[w, h];
            int totalStandable = 0;
            for (int x = 0; x < w; x++)
            {
                for (int y = 1; y < h; y++)
                {
                    bool cellPassable = IsPassable(cats[x, y]);
                    bool belowSupport = IsSupport(cats[x, y - 1]);
                    if (cellPassable && belowSupport)
                    {
                        standable[x, y] = true;
                        totalStandable++;
                    }
                }
            }

            // =========================================================================
            // H1: JUGABILIDAD Y ACCESIBILIDAD (BFS de plataformas)
            // =========================================================================
            bool[,] visited = new bool[w, h];
            var queue = new Queue<Vector2Int>();

            // Semillas de inicio: celdas pisables en las 3 primeras columnas (izquierda)
            for (int x = 0; x < Mathf.Min(3, w); x++)
            {
                for (int y = 1; y < h; y++)
                {
                    if (standable[x, y] && !visited[x, y])
                    {
                        visited[x, y] = true;
                        queue.Enqueue(new Vector2Int(x, y));
                    }
                }
            }

            int maxReachedX = 0;
            int reachableStandable = 0;

            while (queue.Count > 0)
            {
                Vector2Int cur = queue.Dequeue();
                reachableStandable++;
                if (cur.x > maxReachedX) maxReachedX = cur.x;

                int minNx = Mathf.Max(0, cur.x - weights.maxJumpDistance);
                int maxNx = Mathf.Min(w - 1, cur.x + weights.maxJumpDistance);
                int minNy = Mathf.Max(1, cur.y - weights.maxSafeDrop);
                int maxNy = Mathf.Min(h - 1, cur.y + weights.maxJumpHeight);

                for (int nx = minNx; nx <= maxNx; nx++)
                {
                    for (int ny = minNy; ny <= maxNy; ny++)
                    {
                        if (visited[nx, ny] || !standable[nx, ny]) continue;

                        int dx = Mathf.Abs(nx - cur.x);
                        int dy = ny - cur.y;

                        // Restricción de parábola aproximada: saltos altos reducen alcance horizontal
                        if (dy > 0 && dx + dy > weights.maxJumpDistance + weights.maxJumpHeight - 1)
                            continue;

                        if (HasClearJumpArc(cats, w, h, cur.x, cur.y, nx, ny))
                        {
                            visited[nx, ny] = true;
                            queue.Enqueue(new Vector2Int(nx, ny));
                        }
                    }
                }
            }

            float horizontalReach = (w > 1) ? (float)maxReachedX / (w - 1) : 1f;
            float standableReach = (totalStandable > 0) ? (float)reachableStandable / totalStandable : 0f;
            float playability = 0.65f * horizontalReach + 0.35f * standableReach;

            // =========================================================================
            // H2: DESAFÍO Y VERTICALIDAD
            // =========================================================================
            var columnHeights = new List<float>();
            int multiTierColumns = 0;

            for (int x = 0; x < w; x++)
            {
                int tiersInCol = 0;
                int highestStand = -1;
                for (int y = 1; y < h; y++)
                {
                    if (standable[x, y])
                    {
                        tiersInCol++;
                        highestStand = y;
                    }
                }
                if (highestStand >= 0)
                    columnHeights.Add(highestStand);
                if (tiersInCol >= 2)
                    multiTierColumns++;
            }

            float heightStdDev = ComputeStdDev(columnHeights);
            float idealStdDev = Mathf.Max(1.2f, h * 0.18f);
            float stdDevScore = BellCurve(heightStdDev, idealStdDev, idealStdDev * 0.9f);
            float multiTierRatio = (float)multiTierColumns / Mathf.Max(1, w);
            float tierScore = BellCurve(multiTierRatio, 0.35f, 0.30f);
            float verticalitySub = 0.55f * stdDevScore + 0.45f * tierScore;

            float hazardRatio = (float)hazardCount / Mathf.Max(1, totalCells);
            // Densidad saludable de peligros: ~2% a 7% del mapa
            float hazardDensityScore = BellCurve(hazardRatio, 0.04f, 0.045f);
            float hazardValidityPenalty = Mathf.Clamp01((floatingHazards * 0.2f) + (unfairEdgeHazards * 0.25f));
            float hazardSub = Mathf.Clamp01(hazardDensityScore * (1f - hazardValidityPenalty));

            float verticalityChallenge = 0.55f * verticalitySub + 0.45f * hazardSub;

            // =========================================================================
            // H3: BALANCE DE TERRENO Y RECOMPENSAS ALCANZABLES
            // =========================================================================
            float airRatio = (float)airCount / Mathf.Max(1, totalCells);
            float solidPlatRatio = (float)solidOrPlatCount / Mathf.Max(1, totalCells);

            float airScore = BellCurve(airRatio, 0.65f, 0.22f);
            float terrainScore = BellCurve(solidPlatRatio, 0.28f, 0.16f);
            float terrainBalanceSub = 0.5f * airScore + 0.5f * terrainScore;

            // Contar coleccionables alcanzables (en una celda visitada o hasta 2 celdas sobre una celda visitada)
            int reachableCollectibles = 0;
            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++)
                {
                    if (cats[x, y] != TileCategory.Collectible) continue;

                    bool canGrab = false;
                    for (int dy = 0; dy <= 2; dy++)
                    {
                        int checkY = y - dy;
                        if (checkY >= 0 && visited[x, checkY])
                        {
                            canGrab = true;
                            break;
                        }
                    }
                    if (!canGrab && x > 0 && visited[x - 1, y]) canGrab = true;
                    if (!canGrab && x < w - 1 && visited[x + 1, y]) canGrab = true;

                    if (canGrab) reachableCollectibles++;
                }
            }

            float collectibleDensity = (float)collectibleCount / Mathf.Max(1, totalCells);
            float collectibleDensityScore = BellCurve(collectibleDensity, 0.04f, 0.04f);
            float collectibleReachRatio = (collectibleCount > 0)
                ? (float)reachableCollectibles / collectibleCount
                : 0.4f; // Sin monedas no falla, pero obtiene menor puntaje que con recompensas accesibles

            float rewardSub = 0.45f * collectibleDensityScore + 0.55f * collectibleReachRatio;
            float balanceReward = 0.5f * terrainBalanceSub + 0.5f * rewardSub;

            // =========================================================================
            // COMBINACIÓN PONDERADA
            // =========================================================================
            float wSum = weights.playabilityWeight + weights.verticalityChallengeWeight + weights.balanceRewardWeight;
            float total = (wSum > 1e-5f)
                ? (weights.playabilityWeight * playability +
                   weights.verticalityChallengeWeight * verticalityChallenge +
                   weights.balanceRewardWeight * balanceReward) / wSum
                : (playability + verticalityChallenge + balanceReward) / 3f;

            report.totalScore = Mathf.Clamp01(total);
            report.playabilityScore = Mathf.Clamp01(playability);
            report.verticalityChallengeScore = Mathf.Clamp01(verticalityChallenge);
            report.balanceRewardScore = Mathf.Clamp01(balanceReward);

            report.horizontalReachRatio = horizontalReach;
            report.standableReachRatio = standableReach;
            report.totalStandableCells = totalStandable;
            report.reachableStandableCells = reachableStandable;
            report.totalCollectibles = collectibleCount;
            report.reachableCollectibles = reachableCollectibles;
            report.hazardRatio = hazardRatio;
            report.airRatio = airRatio;
            report.solidPlatformRatio = solidPlatRatio;
            report.verticalSpreadNormalized = Mathf.Clamp01(heightStdDev / Mathf.Max(1f, h * 0.3f));
            report.floatingHazardsCount = floatingHazards;

            return report;
        }

        private static bool IsPassable(TileCategory cat)
        {
            return cat == TileCategory.Air || cat == TileCategory.Collectible || cat == TileCategory.Decoration;
        }

        private static bool IsSupport(TileCategory cat)
        {
            return cat == TileCategory.Solid || cat == TileCategory.Platform;
        }

        private static bool HasClearJumpArc(TileCategory[,] cats, int w, int h, int x0, int y0, int x1, int y1)
        {
            int peakY = Mathf.Min(h - 1, Mathf.Max(y0, y1) + (y1 > y0 ? 0 : 1));

            // Verificar subida vertical libre desde origen hasta ápice (plataformas one-way se atraviesan desde abajo)
            for (int y = y0; y <= peakY; y++)
            {
                if (cats[x0, y] == TileCategory.Solid || cats[x0, y] == TileCategory.Hazard)
                    return false;
            }

            // Verificar tramo horizontal en el ápice o interpolado
            int stepX = x1 >= x0 ? 1 : -1;
            int steps = Mathf.Abs(x1 - x0);
            for (int s = 1; s <= steps; s++)
            {
                int cx = x0 + s * stepX;
                float t = (float)s / Mathf.Max(1, steps);
                int arcY = Mathf.RoundToInt(Mathf.Lerp(peakY, y1, t));
                arcY = Mathf.Clamp(arcY, 0, h - 1);

                if (cats[cx, arcY] == TileCategory.Solid || cats[cx, arcY] == TileCategory.Hazard)
                    return false;
            }

            return true;
        }

        private static float ComputeStdDev(List<float> values)
        {
            if (values == null || values.Count <= 1) return 0f;
            float mean = 0f;
            for (int i = 0; i < values.Count; i++) mean += values[i];
            mean /= values.Count;

            float sumSq = 0f;
            for (int i = 0; i < values.Count; i++)
            {
                float d = values[i] - mean;
                sumSq += d * d;
            }
            return Mathf.Sqrt(sumSq / values.Count);
        }

        /// <summary>
        /// Campana gaussiana normalizada [0, 1] centrada en 'ideal' con tolerancia 'sigma'.
        /// </summary>
        private static float BellCurve(float value, float ideal, float sigma)
        {
            if (sigma <= 1e-5f) return Mathf.Approximately(value, ideal) ? 1f : 0f;
            float diff = (value - ideal) / sigma;
            return Mathf.Exp(-0.5f * diff * diff);
        }
    }
}
