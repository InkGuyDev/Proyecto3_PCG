using System;
using UnityEngine;
using MixedInitiativePCG.Data;

namespace MixedInitiativePCG.Algorithms
{
    [Serializable]
    public class GenerationResult
    {
        public bool success;
        public MapGrid generatedGrid;
        public AlgorithmType algorithmUsed;
        public int seedUsed;
        public int backtracksUsed;
        public int restartsUsed;
        public bool hasConflict;
        public Vector2Int conflictCell = new Vector2Int(-1, -1);
        public string diagnosticMessage;

        public static GenerationResult Success(MapGrid grid, AlgorithmType algo, int seed, int backtracks = 0, int restarts = 0, string msg = "Generación completada correctamente.")
        {
            return new GenerationResult
            {
                success = true,
                generatedGrid = grid,
                algorithmUsed = algo,
                seedUsed = seed,
                backtracksUsed = backtracks,
                restartsUsed = restarts,
                hasConflict = false,
                conflictCell = new Vector2Int(-1, -1),
                diagnosticMessage = msg
            };
        }

        public static GenerationResult Failure(AlgorithmType algo, int seed, Vector2Int conflictCell, string message, int backtracks = 0, int restarts = 0)
        {
            return new GenerationResult
            {
                success = false,
                generatedGrid = null,
                algorithmUsed = algo,
                seedUsed = seed,
                backtracksUsed = backtracks,
                restartsUsed = restarts,
                hasConflict = conflictCell.x >= 0 && conflictCell.y >= 0,
                conflictCell = conflictCell,
                diagnosticMessage = message
            };
        }
    }

    [Serializable]
    public class WFCSettings
    {
        [Tooltip("Si está activo, exige que los bordes del mapa respeten los tiles observados en los bordes de los mapas de entrenamiento.")]
        public bool useBorderConstraints = true;
        [Tooltip("Número máximo de retrocesos cronológicos (backtracking) por intento antes de reiniciar.")]
        [Range(0, 500)] public int maxBacktracks = 150;
        [Tooltip("Número máximo de reinicios completos de la región modificable ante contradicciones.")]
        [Range(1, 30)] public int maxRestarts = 10;
        [Tooltip("Evita que el peso de un tile muy frecuente (ej. Aire) anule por completo a tiles raros; 1.0 = frecuencia pura.")]
        [Range(0.2f, 1.5f)] public float weightExponent = 0.85f;
    }

    [Serializable]
    public class MarkovSettings
    {
        public MarkovTraversalOrder traversalOrder = MarkovTraversalOrder.LeftToRight_BottomToTop;
        [Tooltip("Suavizado de Laplace para evitar probabilidades estrictamente cero en contextos no vistos (0 = desactivado).")]
        [Range(0f, 0.25f)] public float laplaceSmoothing = 0.01f;
        [Tooltip("Condiciona también respecto a vecinos fijos/protegidos a la derecha (Este) y arriba/abajo para suavizar uniones en regeneración parcial.")]
        public bool conditionOnFixedForwardNeighbors = true;
        [Tooltip("Si es true y una celda no tiene transición válida hacia un vecino fijo/protegido, informa conflicto en lugar de aplicar backoff suave.")]
        public bool strictBoundaryCompatibility = false;
        [Tooltip("Temperatura de muestreo (<1 más conservador/fiel al ejemplo, >1 más exploratorio).")]
        [Range(0.3f, 2.0f)] public float temperature = 1.0f;
    }
}
