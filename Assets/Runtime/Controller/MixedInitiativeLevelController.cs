using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using MixedInitiativePCG.Data;
using MixedInitiativePCG.Algorithms;
using MixedInitiativePCG.Evaluation;

namespace MixedInitiativePCG.Controller
{
    /// <summary>
    /// Controlador central de la herramienta de Iniciativa Mixta en la escena.
    /// Mantiene el estado persistente del mapa editable, sincroniza la visualización en el Tilemap 2D,
    /// entrena WFC y Cadenas de Markov sobre los mismos ejemplos y coordina el flujo de propuestas/evaluación.
    /// </summary>
    [ExecuteAlways]
    public class MixedInitiativeLevelController : MonoBehaviour
    {
        [Header("Recursos de Escena y Datos (Intercambiables sin modificar código)")]
        public Tilemap targetTilemap;
        public PlatformerTilePalette tilePalette;
        public List<TrainingMapAsset> trainingMaps = new List<TrainingMapAsset>();

        [Header("Estado Persistente del Mapa")]
        public MapGrid currentMap = new MapGrid(24, 12, 0);

        [Header("Configuración de Algoritmos y Heurísticas")]
        public WFCSettings wfcSettings = new WFCSettings();
        public MarkovSettings markovSettings = new MarkovSettings();
        public HeuristicWeights heuristicWeights = new HeuristicWeights();

        public event Action<MapGrid> OnMapRendered;

        // Modelos entrenados en memoria (no serializados)
        [NonSerialized] public WFCModel wfcModel = new WFCModel();
        [NonSerialized] public MarkovModel markovModel = new MarkovModel();

        // Estado de previsualización de propuestas
        [NonSerialized] public List<ProposalCandidate> activeProposals = new List<ProposalCandidate>();
        [NonSerialized] public int selectedProposalIndex = -1;
        [NonSerialized] public HeuristicReport baselineEvaluation;
        [NonSerialized] public bool hasBaselineEvaluation = false;

        // Diagnóstico de estado y conflictos
        [NonSerialized] public string lastStatusMessage = "Listo. Asigna una Paleta y Mapas de Entrenamiento, luego presiona 'Entrenar Modelos'.";
        [NonSerialized] public bool lastStatusIsError = false;
        [NonSerialized] public bool hasConflictCell = false;
        [NonSerialized] public Vector2Int lastConflictCell = new Vector2Int(-1, -1);

        public bool IsPreviewingProposal =>
            selectedProposalIndex >= 0 &&
            activeProposals != null &&
            selectedProposalIndex < activeProposals.Count &&
            activeProposals[selectedProposalIndex] != null &&
            activeProposals[selectedProposalIndex].grid != null;

        public ProposalCandidate ActiveProposal =>
            IsPreviewingProposal ? activeProposals[selectedProposalIndex] : null;

        public bool AreModelsTrained =>
            wfcModel != null && wfcModel.IsTrained && markovModel != null && markovModel.IsTrained;

        private void OnEnable()
        {
            if (currentMap == null)
                currentMap = new MapGrid(24, 12, tilePalette != null ? tilePalette.GetDefaultAirId() : 0);
            currentMap.EnsureValidArrays(tilePalette != null ? tilePalette.GetDefaultAirId() : 0);
        }

        public bool TrainModels()
        {
            wfcModel ??= new WFCModel();
            markovModel ??= new MarkovModel();

            if (tilePalette != null)
                tilePalette.InvalidateCache();

            bool okWfc = wfcModel.Train(trainingMaps, tilePalette, out string wfcMsg);
            bool okMarkov = markovModel.Train(trainingMaps, tilePalette, out string markovMsg);

            if (okWfc && okMarkov)
            {
                lastStatusMessage = $"{wfcMsg}\n{markovMsg}";
                lastStatusIsError = false;
                ClearConflict();
                ReevaluateCurrentMap();
                return true;
            }

            lastStatusMessage = $"{wfcMsg}\n{markovMsg}";
            lastStatusIsError = true;
            return false;
        }

        public void ReevaluateCurrentMap()
        {
            if (currentMap == null || tilePalette == null) return;
            baselineEvaluation = PlatformerHeuristics.Evaluate(currentMap, tilePalette, heuristicWeights);
            hasBaselineEvaluation = true;
        }

        public void RenderToTilemap(MapGrid overrideGrid = null)
        {
            if (targetTilemap == null || tilePalette == null) return;

            MapGrid grid = overrideGrid ?? (IsPreviewingProposal ? ActiveProposal.grid : currentMap);
            if (grid == null) return;

            grid.EnsureValidArrays(tilePalette.GetDefaultAirId());
            targetTilemap.ClearAllTiles();

            for (int y = 0; y < grid.Height; y++)
            {
                for (int x = 0; x < grid.Width; x++)
                {
                    int tileId = grid.GetCell(x, y);
                    TileBase tileAsset = tilePalette.GetTileAsset(tileId);
                    if (tileAsset != null)
                    {
                        targetTilemap.SetTile(new Vector3Int(x, y, 0), tileAsset);
                    }
                }
            }

            targetTilemap.RefreshAllTiles();
            OnMapRendered?.Invoke(grid);
        }

        public void ResizeMap(int newWidth, int newHeight)
        {
            RejectProposals();
            int airId = tilePalette != null ? tilePalette.GetDefaultAirId() : 0;
            currentMap.Resize(newWidth, newHeight, airId);
            ReevaluateCurrentMap();
            RenderToTilemap();
        }

        public void ClearMapToAir(bool alsoClearProtections)
        {
            RejectProposals();
            int airId = tilePalette != null ? tilePalette.GetDefaultAirId() : 0;
            if (alsoClearProtections)
                currentMap.ClearProtections();

            for (int y = 0; y < currentMap.Height; y++)
            {
                for (int x = 0; x < currentMap.Width; x++)
                {
                    if (!currentMap.IsProtected(x, y))
                        currentMap.SetCell(x, y, airId);
                }
            }

            ReevaluateCurrentMap();
            RenderToTilemap();
        }

        public void ApplyManualTileEdit(int x, int y, int tileId, bool autoProtect)
        {
            if (!currentMap.InBounds(x, y)) return;

            // Si había una previsualización pendiente, se descarta antes de editar el mapa real
            if (IsPreviewingProposal)
                RejectProposals();

            currentMap.SetCell(x, y, tileId);
            if (autoProtect)
                currentMap.SetProtected(x, y, true);

            ClearConflict();
            ReevaluateCurrentMap();
            RenderToTilemap(currentMap);
        }

        /// <summary>
        /// Genera un mapa inicial directamente con WFC o Markov (respetando cualquier celda protegida).
        /// </summary>
        public bool GenerateInitialMap(AlgorithmType algorithm, int baseSeed)
        {
            if (!AreModelsTrained && !TrainModels())
                return false;

            RejectProposals();
            ClearConflict();

            GenerationResult res = RunSingleGeneration(algorithm, currentMap, false, baseSeed);
            if (!res.success)
            {
                lastStatusMessage = res.diagnosticMessage;
                lastStatusIsError = true;
                hasConflictCell = res.hasConflict;
                lastConflictCell = res.conflictCell;
                return false;
            }

            currentMap = res.generatedGrid;
            lastStatusMessage = $"Mapa inicial generado. {res.diagnosticMessage}";
            lastStatusIsError = false;
            ReevaluateCurrentMap();
            RenderToTilemap(currentMap);
            return true;
        }

        /// <summary>
        /// Genera N propuestas candidatas (sobre el mapa completo o la región seleccionada),
        /// las evalúa con las heurísticas definidas, las ordena por puntaje y previsualiza la mejor
        /// comparándola frente al estado actual.
        /// </summary>
        public bool GenerateOptimizedProposals(AlgorithmType algorithm, bool partialRegionOnly, int candidateCount, int baseSeed)
        {
            if (!AreModelsTrained && !TrainModels())
                return false;

            if (partialRegionOnly && currentMap.CountSelectedCells() == 0)
            {
                lastStatusMessage = "Selecciona primero una región en la Scene View antes de usar 'Regeneración Parcial'.";
                lastStatusIsError = true;
                return false;
            }

            ReevaluateCurrentMap();
            activeProposals.Clear();
            selectedProposalIndex = -1;
            ClearConflict();

            candidateCount = Mathf.Clamp(candidateCount, 1, 30);
            int failures = 0;
            GenerationResult lastFailure = null;

            for (int i = 0; i < candidateCount; i++)
            {
                int trialSeed = baseSeed + i * 1009;
                GenerationResult res = RunSingleGeneration(algorithm, currentMap, partialRegionOnly, trialSeed);

                if (!res.success)
                {
                    failures++;
                    lastFailure = res;
                    continue;
                }

                HeuristicReport eval = PlatformerHeuristics.Evaluate(res.generatedGrid, tilePalette, heuristicWeights);
                int diffCount = currentMap.GetDifferentCells(res.generatedGrid).Count;

                activeProposals.Add(new ProposalCandidate
                {
                    algorithm = algorithm,
                    seed = res.seedUsed,
                    grid = res.generatedGrid,
                    evaluation = eval,
                    deltaTotalScore = eval.totalScore - baselineEvaluation.totalScore,
                    deltaPlayability = eval.playabilityScore - baselineEvaluation.playabilityScore,
                    deltaVerticality = eval.verticalityChallengeScore - baselineEvaluation.verticalityChallengeScore,
                    deltaBalance = eval.balanceRewardScore - baselineEvaluation.balanceRewardScore,
                    modifiedCellsCount = diffCount,
                    notes = res.diagnosticMessage
                });
            }

            if (activeProposals.Count == 0)
            {
                lastStatusMessage = lastFailure != null
                    ? lastFailure.diagnosticMessage
                    : "No se pudo generar ninguna propuesta válida con las restricciones actuales.";
                lastStatusIsError = true;
                if (lastFailure != null && lastFailure.hasConflict)
                {
                    hasConflictCell = true;
                    lastConflictCell = lastFailure.conflictCell;
                }
                RenderToTilemap(currentMap);
                return false;
            }

            // Ordenar propuestas de mayor a menor puntaje heurístico total
            activeProposals.Sort((a, b) => b.evaluation.totalScore.CompareTo(a.evaluation.totalScore));
            for (int i = 0; i < activeProposals.Count; i++)
                activeProposals[i].rank = i + 1;

            selectedProposalIndex = 0;
            RenderToTilemap(activeProposals[0].grid);

            string scopeLabel = partialRegionOnly ? "la región seleccionada" : "todo el mapa (respetando zonas protegidas)";
            lastStatusMessage =
                $"Se evaluaron {activeProposals.Count}/{candidateCount} propuestas válidas con {algorithm} sobre {scopeLabel}" +
                (failures > 0 ? $" ({failures} descartadas por contradicción)." : ".") +
                " Previsualizando la mejor puntuada. Acepta o rechaza la propuesta.";
            lastStatusIsError = false;
            return true;
        }

        public void SelectProposalForPreview(int index)
        {
            if (activeProposals == null || index < 0 || index >= activeProposals.Count) return;
            selectedProposalIndex = index;
            RenderToTilemap(activeProposals[index].grid);
        }

        public bool AcceptActiveProposal()
        {
            if (!IsPreviewingProposal) return false;

            var chosen = ActiveProposal;
            currentMap = chosen.grid.Clone();
            activeProposals.Clear();
            selectedProposalIndex = -1;
            ClearConflict();

            ReevaluateCurrentMap();
            RenderToTilemap(currentMap);
            lastStatusMessage = $"Propuesta #{chosen.rank} ({chosen.algorithm}, semilla {chosen.seed}) aceptada. Nuevo puntaje: {baselineEvaluation.totalScore * 100f:F1}%.";
            lastStatusIsError = false;
            return true;
        }

        public void RejectProposals()
        {
            if (activeProposals != null)
                activeProposals.Clear();
            selectedProposalIndex = -1;
            RenderToTilemap(currentMap);
        }

        public void ClearConflict()
        {
            hasConflictCell = false;
            lastConflictCell = new Vector2Int(-1, -1);
        }

        private GenerationResult RunSingleGeneration(AlgorithmType algo, MapGrid source, bool partialRegionOnly, int seed)
        {
            return algo == AlgorithmType.WFC
                ? WFCGenerator.Generate(wfcModel, source, partialRegionOnly, wfcSettings, seed)
                : MarkovGenerator.Generate(markovModel, source, partialRegionOnly, markovSettings, seed);
        }
    }
}
