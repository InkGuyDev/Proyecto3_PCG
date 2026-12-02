using System;
using System.Collections.Generic;
using UnityEngine;
using MixedInitiativePCG.Data;

namespace MixedInitiativePCG.Algorithms
{
    /// <summary>
    /// Modelo de Cadenas de Markov 2D aprendido desde ejemplos de entrenamiento.
    /// Utiliza tokens explícitos de borde y tablas jerárquicas para backoff suave:
    ///   1) P(t | Oeste, VerticalPrevio)
    ///   2) P(t | Oeste) y P(t | VerticalPrevio)
    ///   3) P(t) (unigrama)
    /// Adicionalmente aprende P(Este | t) y P(VerticalSiguiente | t) para condicionar
    /// las costuras cuando se regenera una región adyacente a celdas fijas/protegidas.
    /// </summary>
    public class MarkovModel
    {
        public const int BORDER_WEST = -101;
        public const int BORDER_SOUTH = -102;
        public const int BORDER_EAST = -103;
        public const int BORDER_NORTH = -104;

        public List<int> TileIds { get; private set; } = new List<int>();
        public Dictionary<int, int> UnigramCounts { get; private set; } = new Dictionary<int, int>();

        // Para orden Bottom-To-Top: contexto = (West, South)
        public Dictionary<(int west, int south), Dictionary<int, int>> JointBottomUp { get; private set; }
            = new Dictionary<(int, int), Dictionary<int, int>>();

        // Para orden Top-To-Bottom: contexto = (West, North)
        public Dictionary<(int west, int north), Dictionary<int, int>> JointTopDown { get; private set; }
            = new Dictionary<(int, int), Dictionary<int, int>>();

        // Tablas 1D direccionales (para backoff y condicionamiento de bordes fijos)
        public Dictionary<int, Dictionary<int, int>> FromWest { get; private set; } = new Dictionary<int, Dictionary<int, int>>();
        public Dictionary<int, Dictionary<int, int>> FromSouth { get; private set; } = new Dictionary<int, Dictionary<int, int>>();
        public Dictionary<int, Dictionary<int, int>> FromNorth { get; private set; } = new Dictionary<int, Dictionary<int, int>>();

        // Probabilidades hacia adelante: dado tile actual t, qué tan probable es ver neighbor en East / North / South
        public Dictionary<int, Dictionary<int, int>> ToEast { get; private set; } = new Dictionary<int, Dictionary<int, int>>();
        public Dictionary<int, Dictionary<int, int>> ToNorth { get; private set; } = new Dictionary<int, Dictionary<int, int>>();
        public Dictionary<int, Dictionary<int, int>> ToSouth { get; private set; } = new Dictionary<int, Dictionary<int, int>>();

        public int TotalSamples { get; private set; }
        public int TrainingMapsCount { get; private set; }
        public bool IsTrained => TileIds.Count > 0 && TotalSamples > 0;

        public bool Train(List<TrainingMapAsset> trainingAssets, PlatformerTilePalette palette, out string summary)
        {
            TileIds.Clear();
            UnigramCounts.Clear();
            JointBottomUp.Clear();
            JointTopDown.Clear();
            FromWest.Clear();
            FromSouth.Clear();
            FromNorth.Clear();
            ToEast.Clear();
            ToNorth.Clear();
            ToSouth.Clear();
            TotalSamples = 0;
            TrainingMapsCount = 0;

            if (palette == null || trainingAssets == null || trainingAssets.Count == 0)
            {
                summary = "Error Markov: Falta paleta o mapas de entrenamiento.";
                return false;
            }

            var observedIds = new HashSet<int>();

            foreach (var asset in trainingAssets)
            {
                if (asset == null) continue;
                if (!asset.TryParse(palette, out var grid, out var err))
                {
                    Debug.LogWarning($"[MarkovModel] {err}");
                    continue;
                }

                TrainingMapsCount++;
                for (int x = 0; x < grid.Width; x++)
                {
                    for (int y = 0; y < grid.Height; y++)
                    {
                        int current = grid.GetCell(x, y);
                        observedIds.Add(current);
                        TotalSamples++;

                        Increment(UnigramCounts, current);

                        int west  = (x > 0) ? grid.GetCell(x - 1, y) : BORDER_WEST;
                        int east  = (x < grid.Width - 1) ? grid.GetCell(x + 1, y) : BORDER_EAST;
                        int south = (y > 0) ? grid.GetCell(x, y - 1) : BORDER_SOUTH;
                        int north = (y < grid.Height - 1) ? grid.GetCell(x, y + 1) : BORDER_NORTH;

                        IncrementNested(JointBottomUp, (west, south), current);
                        IncrementNested(JointTopDown, (west, north), current);

                        IncrementNested(FromWest, west, current);
                        IncrementNested(FromSouth, south, current);
                        IncrementNested(FromNorth, north, current);

                        IncrementNested(ToEast, current, east);
                        IncrementNested(ToNorth, current, north);
                        IncrementNested(ToSouth, current, south);
                    }
                }
            }

            if (TrainingMapsCount == 0 || observedIds.Count == 0)
            {
                summary = "Error Markov: No se encontraron mapas válidos.";
                return false;
            }

            TileIds.AddRange(observedIds);
            TileIds.Sort();

            summary = $"Markov entrenado con {TrainingMapsCount} mapa(s): {TileIds.Count} tiles, {JointBottomUp.Count} contextos 2D (Oeste+Sur).";
            return true;
        }

        public float GetForwardProbability(Dictionary<int, Dictionary<int, int>> table, int currentTile, int targetNeighbor, float smoothing)
        {
            if (!table.TryGetValue(currentTile, out var counts))
                return smoothing;

            int total = 0;
            foreach (var kv in counts) total += kv.Value;
            counts.TryGetValue(targetNeighbor, out int hits);

            // +1 en vocabulario para incluir posible token de borde
            int vocab = TileIds.Count + 1;
            return (hits + smoothing) / (total + smoothing * vocab);
        }

        private static void Increment<TKey>(Dictionary<TKey, int> dict, TKey key)
        {
            dict.TryGetValue(key, out int count);
            dict[key] = count + 1;
        }

        private static void IncrementNested<TOuter>(Dictionary<TOuter, Dictionary<int, int>> table, TOuter key, int value)
        {
            if (!table.TryGetValue(key, out var inner))
            {
                inner = new Dictionary<int, int>();
                table[key] = inner;
            }
            inner.TryGetValue(value, out int count);
            inner[value] = count + 1;
        }
    }
}
