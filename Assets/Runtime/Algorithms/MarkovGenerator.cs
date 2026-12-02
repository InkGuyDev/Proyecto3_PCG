using System;
using System.Collections.Generic;
using UnityEngine;
using MixedInitiativePCG.Data;

namespace MixedInitiativePCG.Algorithms
{
    /// <summary>
    /// Generador basado en Cadenas de Markov 2D con orden configurable (por defecto Izquierda->Derecha, Abajo->Arriba),
    /// manejo explícito de límites del mapa, backoff jerárquico y condicionamiento bayesiano hacia vecinos fijos/protegidos.
    /// </summary>
    public class MarkovGenerator
    {
        public static GenerationResult Generate(
            MarkovModel model,
            MapGrid sourceGrid,
            bool partialRegionOnly,
            MarkovSettings settings,
            int seed)
        {
            if (model == null || !model.IsTrained)
            {
                return GenerationResult.Failure(
                    AlgorithmType.Markov, seed, new Vector2Int(-1, -1),
                    "El modelo de Markov no está entrenado. Entrena primero con al menos un mapa de ejemplo.");
            }

            if (sourceGrid == null)
            {
                return GenerationResult.Failure(
                    AlgorithmType.Markov, seed, new Vector2Int(-1, -1),
                    "El mapa fuente es nulo.");
            }

            settings ??= new MarkovSettings();

            int modifiableCount = sourceGrid.CountModifiableCells(partialRegionOnly);
            if (modifiableCount == 0)
            {
                return GenerationResult.Failure(
                    AlgorithmType.Markov, seed, new Vector2Int(-1, -1),
                    partialRegionOnly
                        ? "No hay celdas modificables en la región seleccionada."
                        : "Todas las celdas del mapa están protegidas.");
            }

            var rng = new System.Random(seed);
            MapGrid result = sourceGrid.Clone();
            int width = result.Width;
            int height = result.Height;
            bool bottomToTop = settings.traversalOrder == MarkovTraversalOrder.LeftToRight_BottomToTop;

            int backoffCount = 0;

            for (int x = 0; x < width; x++)
            {
                int yStart = bottomToTop ? 0 : height - 1;
                int yEnd   = bottomToTop ? height : -1;
                int yStep  = bottomToTop ? 1 : -1;

                for (int y = yStart; y != yEnd; y += yStep)
                {
                    // Preservar estrictamente zonas protegidas y celdas fuera de la región seleccionada
                    if (!sourceGrid.IsModifiable(x, y, partialRegionOnly))
                        continue;

                    int west = (x > 0) ? result.GetCell(x - 1, y) : MarkovModel.BORDER_WEST;
                    int prevVertical = bottomToTop
                        ? ((y > 0) ? result.GetCell(x, y - 1) : MarkovModel.BORDER_SOUTH)
                        : ((y < height - 1) ? result.GetCell(x, y + 1) : MarkovModel.BORDER_NORTH);

                    // 1. Obtener distribución condicional base con backoff jerárquico
                    float[] probs = ComputeBaseDistribution(model, west, prevVertical, bottomToTop, settings.laplaceSmoothing, out bool usedBackoff);
                    if (usedBackoff) backoffCount++;

                    // 2. Condicionamiento hacia vecinos fijos/protegidos en dirección futura (Este y VerticalSiguiente)
                    if (settings.conditionOnFixedForwardNeighbors)
                    {
                        float forwardSmooth = settings.strictBoundaryCompatibility ? 0f : Mathf.Max(0.002f, settings.laplaceSmoothing);

                        // Vecino Este: si es borde o una celda fija/protegida
                        bool eastIsFixed = (x == width - 1) || !sourceGrid.IsModifiable(x + 1, y, partialRegionOnly);
                        if (eastIsFixed)
                        {
                            int eastVal = (x < width - 1) ? result.GetCell(x + 1, y) : MarkovModel.BORDER_EAST;
                            for (int i = 0; i < model.TileIds.Count; i++)
                                probs[i] *= model.GetForwardProbability(model.ToEast, model.TileIds[i], eastVal, forwardSmooth);
                        }

                        // Vecino Vertical siguiente (Norte en bottom-up, Sur en top-down)
                        int nextY = y + yStep;
                        bool nextVertIsFixed = (nextY < 0 || nextY >= height) || !sourceGrid.IsModifiable(x, nextY, partialRegionOnly);
                        if (nextVertIsFixed)
                        {
                            int nextVertVal = (nextY >= 0 && nextY < height)
                                ? result.GetCell(x, nextY)
                                : (bottomToTop ? MarkovModel.BORDER_NORTH : MarkovModel.BORDER_SOUTH);

                            var forwardTable = bottomToTop ? model.ToNorth : model.ToSouth;
                            for (int i = 0; i < model.TileIds.Count; i++)
                                probs[i] *= model.GetForwardProbability(forwardTable, model.TileIds[i], nextVertVal, forwardSmooth);
                        }
                    }

                    // 3. Aplicar temperatura y normalizar
                    float sum = 0f;
                    float invTemp = 1f / Mathf.Max(0.1f, settings.temperature);
                    for (int i = 0; i < probs.Length; i++)
                    {
                        if (probs[i] > 0f)
                        {
                            probs[i] = Mathf.Pow(probs[i], invTemp);
                            sum += probs[i];
                        }
                    }

                    if (sum <= 1e-12f)
                    {
                        if (settings.strictBoundaryCompatibility)
                        {
                            return GenerationResult.Failure(
                                AlgorithmType.Markov,
                                seed,
                                new Vector2Int(x, y),
                                $"Conflicto estricto de Markov en celda ({x}, {y}): ninguna transición aprendida conecta simultáneamente con el contexto previo y el vecino fijo/protegido adyacente. El mapa no fue alterado.");
                        }

                        // Fallback seguro al unigrama si el suavizado es 0
                        probs = ComputeUnigramDistribution(model);
                        sum = 1f;
                    }

                    int chosenId = Sample(model.TileIds, probs, sum, rng);
                    result.SetCell(x, y, chosenId);
                }
            }

            if (!result.VerifyPreservationAgainst(sourceGrid, partialRegionOnly, out Vector2Int violated))
            {
                return GenerationResult.Failure(
                    AlgorithmType.Markov, seed, violated,
                    $"Error interno de preservación en ({violated.x}, {violated.y}).");
            }

            return GenerationResult.Success(
                result,
                AlgorithmType.Markov,
                seed,
                0,
                0,
                $"Markov exitoso (semilla {seed}, orden: {settings.traversalOrder}, backoffs: {backoffCount}).");
        }

        private static float[] ComputeBaseDistribution(
            MarkovModel model,
            int west,
            int prevVertical,
            bool bottomToTop,
            float smoothing,
            out bool usedBackoff)
        {
            int n = model.TileIds.Count;
            float[] probs = new float[n];
            usedBackoff = false;

            var jointTable = bottomToTop ? model.JointBottomUp : model.JointTopDown;
            if (jointTable.TryGetValue((west, prevVertical), out var jointCounts) && jointCounts.Count > 0)
            {
                FillNormalized(model.TileIds, jointCounts, smoothing, probs);
                return probs;
            }

            // Nivel 2: Backoff a combinación de contextos 1D (Oeste y VerticalPrevio)
            usedBackoff = true;
            var vertTable = bottomToTop ? model.FromSouth : model.FromNorth;
            bool hasWest = model.FromWest.TryGetValue(west, out var westCounts) && westCounts.Count > 0;
            bool hasVert = vertTable.TryGetValue(prevVertical, out var vertCounts) && vertCounts.Count > 0;

            if (hasWest && hasVert)
            {
                float[] pW = new float[n];
                float[] pV = new float[n];
                FillNormalized(model.TileIds, westCounts, smoothing, pW);
                FillNormalized(model.TileIds, vertCounts, smoothing, pV);

                // Combinación multiplicativa suave (prioriza acuerdos entre ambos ejes)
                float total = 0f;
                for (int i = 0; i < n; i++)
                {
                    probs[i] = (pW[i] + 0.01f) * (pV[i] + 0.01f);
                    total += probs[i];
                }
                if (total > 0f)
                    for (int i = 0; i < n; i++) probs[i] /= total;
                return probs;
            }
            if (hasWest)
            {
                FillNormalized(model.TileIds, westCounts, smoothing, probs);
                return probs;
            }
            if (hasVert)
            {
                FillNormalized(model.TileIds, vertCounts, smoothing, probs);
                return probs;
            }

            // Nivel 3: Fallback a distribución unigrama
            return ComputeUnigramDistribution(model);
        }

        private static void FillNormalized(List<int> tileIds, Dictionary<int, int> counts, float smoothing, float[] outProbs)
        {
            int total = 0;
            foreach (var kv in counts) total += kv.Value;

            float denom = total + smoothing * tileIds.Count;
            if (denom <= 0f) denom = 1f;

            for (int i = 0; i < tileIds.Count; i++)
            {
                counts.TryGetValue(tileIds[i], out int c);
                outProbs[i] = (c + smoothing) / denom;
            }
        }

        private static float[] ComputeUnigramDistribution(MarkovModel model)
        {
            int n = model.TileIds.Count;
            float[] probs = new float[n];
            float denom = Mathf.Max(1, model.TotalSamples);
            for (int i = 0; i < n; i++)
            {
                model.UnigramCounts.TryGetValue(model.TileIds[i], out int c);
                probs[i] = c / denom;
            }
            return probs;
        }

        private static int Sample(List<int> tileIds, float[] probs, float sum, System.Random rng)
        {
            double roll = rng.NextDouble() * sum;
            float accum = 0f;
            for (int i = 0; i < tileIds.Count; i++)
            {
                accum += probs[i];
                if (roll <= accum)
                    return tileIds[i];
            }
            return tileIds[tileIds.Count - 1];
        }
    }
}
