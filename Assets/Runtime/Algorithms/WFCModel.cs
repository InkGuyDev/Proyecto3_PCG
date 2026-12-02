using System;
using System.Collections.Generic;
using UnityEngine;
using MixedInitiativePCG.Data;

namespace MixedInitiativePCG.Algorithms
{
    /// <summary>
    /// Modelo de adyacencias direccionales (N, E, S, O), pesos de frecuencia y restricciones de borde
    /// aprendido automáticamente desde una o más TrainingMapAsset.
    /// </summary>
    public class WFCModel
    {
        // 0 = North (0, +1), 1 = East (+1, 0), 2 = South (0, -1), 3 = West (-1, 0)
        public static readonly Vector2Int[] Directions =
        {
            new Vector2Int(0, 1),
            new Vector2Int(1, 0),
            new Vector2Int(0, -1),
            new Vector2Int(-1, 0)
        };

        public static int OppositeDir(int dir) => (dir + 2) & 3;

        public List<int> TileIds { get; private set; } = new List<int>();
        public Dictionary<int, int> TileIdToIndex { get; private set; } = new Dictionary<int, int>();
        public float[] TileWeights { get; private set; }
        public bool[,,] Allowed { get; private set; } // [tileA, dir, tileB]
        public bool[,] AllowedAtBorder { get; private set; } // [dir, tile] (dir=0 top, 1 right, 2 bottom, 3 left)

        public int TileCount => TileIds.Count;
        public int TotalAdjacencyRules { get; private set; }
        public int TrainingMapsCount { get; private set; }
        public bool IsTrained => TileCount > 0 && Allowed != null;

        public bool Train(List<TrainingMapAsset> trainingAssets, PlatformerTilePalette palette, out string summary)
        {
            TileIds.Clear();
            TileIdToIndex.Clear();
            TotalAdjacencyRules = 0;
            TrainingMapsCount = 0;

            if (palette == null || trainingAssets == null || trainingAssets.Count == 0)
            {
                summary = "Error WFC: Falta paleta o mapas de entrenamiento.";
                return false;
            }

            var parsedGrids = new List<MapGrid>();
            var observedIds = new HashSet<int>();

            foreach (var asset in trainingAssets)
            {
                if (asset == null) continue;
                if (asset.TryParse(palette, out var grid, out var err))
                {
                    parsedGrids.Add(grid);
                    for (int y = 0; y < grid.Height; y++)
                        for (int x = 0; x < grid.Width; x++)
                            observedIds.Add(grid.GetCell(x, y));
                }
                else
                {
                    Debug.LogWarning($"[WFCModel] {err}");
                }
            }

            if (parsedGrids.Count == 0 || observedIds.Count == 0)
            {
                summary = "Error WFC: No se pudo parsear ningún mapa de entrenamiento válido.";
                return false;
            }

            TrainingMapsCount = parsedGrids.Count;
            TileIds.AddRange(observedIds);
            TileIds.Sort();

            int tCount = TileIds.Count;
            for (int i = 0; i < tCount; i++)
                TileIdToIndex[TileIds[i]] = i;

            TileWeights = new float[tCount];
            Allowed = new bool[tCount, 4, tCount];
            AllowedAtBorder = new bool[4, tCount];

            foreach (var grid in parsedGrids)
            {
                for (int y = 0; y < grid.Height; y++)
                {
                    for (int x = 0; x < grid.Width; x++)
                    {
                        int idA = grid.GetCell(x, y);
                        int idxA = TileIdToIndex[idA];
                        TileWeights[idxA] += 1f;

                        // Restricciones de borde observadas
                        if (y == grid.Height - 1) AllowedAtBorder[0, idxA] = true; // Norte (techo)
                        if (x == grid.Width - 1)  AllowedAtBorder[1, idxA] = true; // Este (derecha)
                        if (y == 0)               AllowedAtBorder[2, idxA] = true; // Sur (suelo)
                        if (x == 0)               AllowedAtBorder[3, idxA] = true; // Oeste (izquierda)

                        // Adyacencias direccionales (N, E, S, O)
                        for (int d = 0; d < 4; d++)
                        {
                            int nx = x + Directions[d].x;
                            int ny = y + Directions[d].y;
                            if (!grid.InBounds(nx, ny)) continue;

                            int idB = grid.GetCell(nx, ny);
                            int idxB = TileIdToIndex[idB];

                            if (!Allowed[idxA, d, idxB])
                            {
                                Allowed[idxA, d, idxB] = true;
                                TotalAdjacencyRules++;
                            }
                            int opp = OppositeDir(d);
                            if (!Allowed[idxB, opp, idxA])
                            {
                                Allowed[idxB, opp, idxA] = true;
                                TotalAdjacencyRules++;
                            }
                        }
                    }
                }
            }

            summary = $"WFC entrenado con {TrainingMapsCount} mapa(s): {tCount} tipos de tile, {TotalAdjacencyRules} reglas direccionales.";
            return true;
        }
    }
}
