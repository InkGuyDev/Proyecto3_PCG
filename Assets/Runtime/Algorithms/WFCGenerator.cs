using System;
using System.Collections.Generic;
using UnityEngine;
using MixedInitiativePCG.Data;

namespace MixedInitiativePCG.Algorithms
{
    /// <summary>
    /// Implementación de Wave Function Collapse (WFC) con observación por mínima entropía de Shannon,
    /// propagación AC-3 por cola, respeto estricto de zonas protegidas/fijas y resolución de contradicciones
    /// mediante Backtracking cronológico acotado + reinicios controlados.
    /// </summary>
    public class WFCGenerator
    {
        private struct BacktrackFrame
        {
            public bool[] domainSnapshot; // tamaño cellCount * tileCount
            public int cellIndex;
            public int chosenTileIndex;
        }

        public static GenerationResult Generate(
            WFCModel model,
            MapGrid sourceGrid,
            bool partialRegionOnly,
            WFCSettings settings,
            int seed)
        {
            if (model == null || !model.IsTrained)
            {
                return GenerationResult.Failure(
                    AlgorithmType.WFC, seed, new Vector2Int(-1, -1),
                    "El modelo WFC no está entrenado. Entrena primero con al menos un mapa de ejemplo.");
            }

            if (sourceGrid == null)
            {
                return GenerationResult.Failure(
                    AlgorithmType.WFC, seed, new Vector2Int(-1, -1),
                    "El mapa fuente es nulo.");
            }

            settings ??= new WFCSettings();

            int width = sourceGrid.Width;
            int height = sourceGrid.Height;
            int cellCount = width * height;
            int tileCount = model.TileCount;

            int modifiableCount = sourceGrid.CountModifiableCells(partialRegionOnly);
            if (modifiableCount == 0)
            {
                return GenerationResult.Failure(
                    AlgorithmType.WFC, seed, new Vector2Int(-1, -1),
                    partialRegionOnly
                        ? "No hay celdas modificables en la región seleccionada (todas están protegidas o no hay región seleccionada)."
                        : "Todas las celdas del mapa están protegidas. Desbloquea al menos una celda para generar.");
            }

            // Precomputar pesos ajustados por exponente
            float[] adjustedWeights = new float[tileCount];
            for (int t = 0; t < tileCount; t++)
                adjustedWeights[t] = Mathf.Pow(Mathf.Max(0.001f, model.TileWeights[t]), settings.weightExponent);

            bool[] modifiableMask = new bool[cellCount];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    modifiableMask[y * width + x] = sourceGrid.IsModifiable(x, y, partialRegionOnly);

            Vector2Int lastConflict = new Vector2Int(-1, -1);
            int totalBacktracks = 0;

            for (int restart = 0; restart < settings.maxRestarts; restart++)
            {
                var rng = new System.Random(seed + restart * 7919);
                bool[] domains = new bool[cellCount * tileCount];
                var propQueue = new Queue<int>();
                var inQueue = new bool[cellCount];

                // 1. Inicializar superposición y celdas fijas/protegidas
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        int cIdx = y * width + x;
                        int baseOffset = cIdx * tileCount;

                        if (!modifiableMask[cIdx])
                        {
                            int fixedId = sourceGrid.GetCell(x, y);
                            if (model.TileIdToIndex.TryGetValue(fixedId, out int fixedTIdx))
                            {
                                domains[baseOffset + fixedTIdx] = true;
                            }
                            else
                            {
                                // Si el usuario pintó manualmente un tile que no aparece en el entrenamiento,
                                // no restringimos sus vecinos para evitar bloqueos falsos, pero jamás sobrescribimos esta celda.
                                for (int t = 0; t < tileCount; t++)
                                    domains[baseOffset + t] = true;
                            }
                        }
                        else
                        {
                            for (int t = 0; t < tileCount; t++)
                                domains[baseOffset + t] = true;

                            if (settings.useBorderConstraints)
                            {
                                bool pruned = false;
                                if (y == height - 1) pruned |= IntersectBorder(domains, baseOffset, model, 0);
                                if (x == width - 1)  pruned |= IntersectBorder(domains, baseOffset, model, 1);
                                if (y == 0)          pruned |= IntersectBorder(domains, baseOffset, model, 2);
                                if (x == 0)          pruned |= IntersectBorder(domains, baseOffset, model, 3);

                                if (pruned)
                                {
                                    propQueue.Enqueue(cIdx);
                                    inQueue[cIdx] = true;
                                }
                            }
                        }
                    }
                }

                // 2. Encolar celdas fijas que colindan con la región modificable para propagar sus restricciones hacia adentro
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        int cIdx = y * width + x;
                        if (modifiableMask[cIdx]) continue;

                        bool touchesModifiable = false;
                        for (int d = 0; d < 4; d++)
                        {
                            int nx = x + WFCModel.Directions[d].x;
                            int ny = y + WFCModel.Directions[d].y;
                            if (sourceGrid.InBounds(nx, ny) && modifiableMask[ny * width + nx])
                            {
                                touchesModifiable = true;
                                break;
                            }
                        }

                        if (touchesModifiable && !inQueue[cIdx])
                        {
                            propQueue.Enqueue(cIdx);
                            inQueue[cIdx] = true;
                        }
                    }
                }

                // Propagación inicial desde el contexto fijo del diseñador
                if (!Propagate(model, domains, modifiableMask, width, height, propQueue, inQueue, out Vector2Int initConflict))
                {
                    lastConflict = initConflict;
                    // Si falla en propagación inicial, ningún reinicio aleatorio resolverá restricciones fijas incompatibles
                    return GenerationResult.Failure(
                        AlgorithmType.WFC,
                        seed,
                        initConflict,
                        $"Conflicto inmediato en celda ({initConflict.x}, {initConflict.y}): las celdas protegidas o el borde adyacente no tienen ningún tile compatible según las reglas aprendidas. El mapa original se mantuvo intacto.",
                        totalBacktracks,
                        restart);
                }

                // 3. Bucle principal: Observación (mínima entropía) -> Colapso -> Propagación + Backtracking
                var stack = new Stack<BacktrackFrame>();
                int attemptBacktracks = 0;
                bool solved = false;
                bool failedAttempt = false;

                while (!solved && !failedAttempt)
                {
                    int nextCell = SelectMinEntropyCell(domains, modifiableMask, adjustedWeights, cellCount, tileCount, rng, out int remainingCount);

                    if (nextCell == -2)
                    {
                        // Todas las celdas modificables están colapsadas (dominio de tamaño 1)
                        solved = true;
                        break;
                    }

                    if (nextCell == -1 || remainingCount <= 0)
                    {
                        // Contradicción detectada -> Backtracking
                        if (!TryBacktrack(stack, ref domains, ref attemptBacktracks, ref totalBacktracks, settings.maxBacktracks,
                                          model, modifiableMask, width, height, tileCount, out Vector2Int btConflict))
                        {
                            if (btConflict.x >= 0) lastConflict = btConflict;
                            failedAttempt = true;
                        }
                        continue;
                    }

                    int chosenTile = WeightedPick(domains, nextCell * tileCount, adjustedWeights, tileCount, rng);
                    if (chosenTile < 0)
                    {
                        failedAttempt = true;
                        break;
                    }

                    // Guardar snapshot para backtracking si aún hay más de 1 opción
                    if (remainingCount > 1 && attemptBacktracks < settings.maxBacktracks)
                    {
                        var snap = new bool[domains.Length];
                        Array.Copy(domains, snap, domains.Length);
                        stack.Push(new BacktrackFrame
                        {
                            domainSnapshot = snap,
                            cellIndex = nextCell,
                            chosenTileIndex = chosenTile
                        });
                    }

                    // Colapsar celda al tile escogido
                    int offset = nextCell * tileCount;
                    for (int t = 0; t < tileCount; t++)
                        domains[offset + t] = (t == chosenTile);

                    propQueue.Clear();
                    Array.Clear(inQueue, 0, inQueue.Length);
                    propQueue.Enqueue(nextCell);
                    inQueue[nextCell] = true;

                    if (!Propagate(model, domains, modifiableMask, width, height, propQueue, inQueue, out Vector2Int propConflict))
                    {
                        lastConflict = propConflict;
                        if (!TryBacktrack(stack, ref domains, ref attemptBacktracks, ref totalBacktracks, settings.maxBacktracks,
                                          model, modifiableMask, width, height, tileCount, out Vector2Int btConflict))
                        {
                            if (btConflict.x >= 0) lastConflict = btConflict;
                            failedAttempt = true;
                        }
                    }
                }

                if (solved)
                {
                    MapGrid resultGrid = sourceGrid.Clone();
                    for (int y = 0; y < height; y++)
                    {
                        for (int x = 0; x < width; x++)
                        {
                            int cIdx = y * width + x;
                            if (!modifiableMask[cIdx]) continue; // Preserva estrictamente todo lo fijo/protegido

                            int offset = cIdx * tileCount;
                            for (int t = 0; t < tileCount; t++)
                            {
                                if (domains[offset + t])
                                {
                                    resultGrid.SetCell(x, y, model.TileIds[t]);
                                    break;
                                }
                            }
                        }
                    }

                    // Doble verificación de seguridad: jamás alterar zonas protegidas ni externas
                    if (!resultGrid.VerifyPreservationAgainst(sourceGrid, partialRegionOnly, out Vector2Int violated))
                    {
                        return GenerationResult.Failure(
                            AlgorithmType.WFC, seed, violated,
                            $"Error interno de preservación en ({violated.x}, {violated.y}). Operación cancelada.");
                    }

                    return GenerationResult.Success(
                        resultGrid,
                        AlgorithmType.WFC,
                        seed + restart * 7919,
                        totalBacktracks,
                        restart,
                        $"WFC exitoso (semilla {seed + restart * 7919}, backtracks: {totalBacktracks}, reinicios: {restart}).");
                }
            }

            return GenerationResult.Failure(
                AlgorithmType.WFC,
                seed,
                lastConflict,
                $"WFC no encontró solución tras {settings.maxRestarts} reinicios y {totalBacktracks} backtracks (última contradicción en ({lastConflict.x}, {lastConflict.y})). Sugerencia: amplía la región editable, reduce celdas bloqueadas o desactiva 'Restricciones de borde'.",
                totalBacktracks,
                settings.maxRestarts);
        }

        private static bool IntersectBorder(bool[] domains, int baseOffset, WFCModel model, int borderDir)
        {
            bool changed = false;
            int tileCount = model.TileCount;
            for (int t = 0; t < tileCount; t++)
            {
                if (domains[baseOffset + t] && !model.AllowedAtBorder[borderDir, t])
                {
                    domains[baseOffset + t] = false;
                    changed = true;
                }
            }
            return changed;
        }

        private static bool TryBacktrack(
            Stack<BacktrackFrame> stack,
            ref bool[] domains,
            ref int attemptBacktracks,
            ref int totalBacktracks,
            int maxBacktracks,
            WFCModel model,
            bool[] modifiableMask,
            int width,
            int height,
            int tileCount,
            out Vector2Int conflictCell)
        {
            conflictCell = new Vector2Int(-1, -1);
            var propQueue = new Queue<int>();
            var inQueue = new bool[width * height];

            while (stack.Count > 0 && attemptBacktracks < maxBacktracks)
            {
                attemptBacktracks++;
                totalBacktracks++;

                var frame = stack.Pop();
                domains = frame.domainSnapshot;
                // Descartar la rama que llevó a contradicción
                domains[frame.cellIndex * tileCount + frame.chosenTileIndex] = false;

                // Verificar si quedó alguna opción en esta celda
                int count = 0;
                int offset = frame.cellIndex * tileCount;
                for (int t = 0; t < tileCount; t++)
                    if (domains[offset + t]) count++;

                if (count == 0)
                {
                    conflictCell = new Vector2Int(frame.cellIndex % width, frame.cellIndex / width);
                    continue;
                }

                propQueue.Clear();
                Array.Clear(inQueue, 0, inQueue.Length);
                propQueue.Enqueue(frame.cellIndex);
                inQueue[frame.cellIndex] = true;

                if (Propagate(model, domains, modifiableMask, width, height, propQueue, inQueue, out conflictCell))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool Propagate(
            WFCModel model,
            bool[] domains,
            bool[] modifiableMask,
            int width,
            int height,
            Queue<int> queue,
            bool[] inQueue,
            out Vector2Int conflictCell)
        {
            conflictCell = new Vector2Int(-1, -1);
            int tileCount = model.TileCount;

            while (queue.Count > 0)
            {
                int currentIdx = queue.Dequeue();
                inQueue[currentIdx] = false;

                int cx = currentIdx % width;
                int cy = currentIdx / width;
                int cOffset = currentIdx * tileCount;

                for (int d = 0; d < 4; d++)
                {
                    int nx = cx + WFCModel.Directions[d].x;
                    int ny = cy + WFCModel.Directions[d].y;
                    if (nx < 0 || nx >= width || ny < 0 || ny >= height) continue;

                    int nIdx = ny * width + nx;
                    // Nunca modificar el dominio de una celda fija o protegida
                    if (!modifiableMask[nIdx]) continue;

                    int nOffset = nIdx * tileCount;
                    bool neighborChanged = false;
                    int remaining = 0;

                    for (int tN = 0; tN < tileCount; tN++)
                    {
                        if (!domains[nOffset + tN]) continue;

                        bool hasSupport = false;
                        for (int tC = 0; tC < tileCount; tC++)
                        {
                            if (domains[cOffset + tC] && model.Allowed[tC, d, tN])
                            {
                                hasSupport = true;
                                break;
                            }
                        }

                        if (!hasSupport)
                        {
                            domains[nOffset + tN] = false;
                            neighborChanged = true;
                        }
                        else
                        {
                            remaining++;
                        }
                    }

                    if (remaining == 0)
                    {
                        conflictCell = new Vector2Int(nx, ny);
                        return false;
                    }

                    if (neighborChanged && !inQueue[nIdx])
                    {
                        queue.Enqueue(nIdx);
                        inQueue[nIdx] = true;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Selecciona la celda modificable no colapsada con menor entropía de Shannon.
        /// Retorna -2 si todas las celdas modificables están colapsadas; -1 si hay contradicción.
        /// </summary>
        private static int SelectMinEntropyCell(
            bool[] domains,
            bool[] modifiableMask,
            float[] weights,
            int cellCount,
            int tileCount,
            System.Random rng,
            out int minRemainingCount)
        {
            float minEntropy = float.MaxValue;
            int bestCell = -2;
            minRemainingCount = 0;

            for (int c = 0; c < cellCount; c++)
            {
                if (!modifiableMask[c]) continue;

                int offset = c * tileCount;
                int count = 0;
                float sumW = 0f;
                float sumWLogW = 0f;

                for (int t = 0; t < tileCount; t++)
                {
                    if (!domains[offset + t]) continue;
                    count++;
                    float w = weights[t];
                    sumW += w;
                    sumWLogW += w * Mathf.Log(w);
                }

                if (count == 0)
                {
                    minRemainingCount = 0;
                    return -1;
                }

                if (count == 1) continue; // Ya colapsada

                // Entropía de Shannon + ruido mínimo para desempate estocástico
                float entropy = Mathf.Log(sumW) - (sumWLogW / sumW) + (float)rng.NextDouble() * 1e-4f;
                if (entropy < minEntropy)
                {
                    minEntropy = entropy;
                    bestCell = c;
                    minRemainingCount = count;
                }
            }

            return bestCell;
        }

        private static int WeightedPick(bool[] domains, int offset, float[] weights, int tileCount, System.Random rng)
        {
            float total = 0f;
            for (int t = 0; t < tileCount; t++)
                if (domains[offset + t]) total += weights[t];

            if (total <= 0f) return -1;

            double roll = rng.NextDouble() * total;
            float accum = 0f;
            int lastValid = -1;

            for (int t = 0; t < tileCount; t++)
            {
                if (!domains[offset + t]) continue;
                lastValid = t;
                accum += weights[t];
                if (roll <= accum)
                    return t;
            }

            return lastValid;
        }
    }
}
