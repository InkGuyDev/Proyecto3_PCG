using System;
using UnityEngine;

namespace MixedInitiativePCG.Evaluation
{
    [Serializable]
    public class HeuristicWeights
    {
        [Header("Pesos de Heurísticas (Combinación Lineal Ponderada)")]
        [Range(0f, 3f)] public float playabilityWeight = 1.5f;
        [Range(0f, 3f)] public float verticalityChallengeWeight = 1.0f;
        [Range(0f, 3f)] public float balanceRewardWeight = 1.0f;

        [Header("Parámetros Físicos del Jugador (para BFS de Jugabilidad)")]
        [Range(1, 6)] public int maxJumpHeight = 3;
        [Range(1, 8)] public int maxJumpDistance = 4;
        [Range(2, 12)] public int maxSafeDrop = 8;
    }

    [Serializable]
    public struct HeuristicReport
    {
        public float totalScore;
        public float playabilityScore;
        public float verticalityChallengeScore;
        public float balanceRewardScore;

        // Métricas diagnósticas detalladas para transparencia en interfaz y defensa
        public float horizontalReachRatio;
        public float standableReachRatio;
        public int totalStandableCells;
        public int reachableStandableCells;
        public int totalCollectibles;
        public int reachableCollectibles;
        public float hazardRatio;
        public float airRatio;
        public float solidPlatformRatio;
        public float verticalSpreadNormalized;
        public int floatingHazardsCount;

        public string BuildSummaryText()
        {
            return
                $"Total: {totalScore * 100f:F1}% | " +
                $"Jugabilidad: {playabilityScore * 100f:F1}% (Avance H: {horizontalReachRatio * 100f:F0}%) | " +
                $"Desafío/Vert.: {verticalityChallengeScore * 100f:F1}% | " +
                $"Balance/Recomp.: {balanceRewardScore * 100f:F1}% (Monedas alc.: {reachableCollectibles}/{totalCollectibles})";
        }
    }
}
