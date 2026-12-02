using System;
using UnityEditor;
using UnityEngine;
using MixedInitiativePCG.Controller;
using MixedInitiativePCG.Data;
using MixedInitiativePCG.Evaluation;
using MixedInitiativePCG.Playtest;

namespace MixedInitiativePCG.EditorTools
{
    public enum SceneToolMode
    {
        Navigate = 0,
        PaintTile = 1,
        ProtectCells = 2,
        SelectRegionRect = 3,
        SelectRegionBrush = 4
    }

    /// <summary>
    /// Ventana principal del editor de Unity para co-creación de niveles 2D (Plataformas)
    /// mediante WFC, Cadenas de Markov, edición manual, protección de zonas y optimización por heurísticas.
    /// </summary>
    public class MixedInitiativeEditorWindow : EditorWindow
    {
        private MixedInitiativeLevelController _controller;
        private Vector2 _scrollPos;

        // Estado de herramientas de escena
        private SceneToolMode _toolMode = SceneToolMode.PaintTile;
        private int _selectedPaintTileId = 1;
        private bool _autoProtectManualEdits = true;
        private bool _protectBrushValue = true; // true = proteger, false = desbloquear
        private bool _showGridOverlay = true;
        private bool _showDiffOverlay = true;

        // Parámetros de generación y optimización
        private AlgorithmType _selectedAlgorithm = AlgorithmType.WFC;
        private bool _partialRegionOnly = false;
        private int _candidateCount = 8;
        private bool _randomizeSeed = true;
        private int _manualSeed = 12345;

        // Dimensiones rápidas
        private int _resizeW = 24;
        private int _resizeH = 12;

        // Estado de arrastre rectangular en Scene View
        private bool _isDraggingRect = false;
        private Vector2Int _rectStartCell;
        private Vector2Int _rectCurrentCell;

        [MenuItem("Tools/Mixed-Initiative PCG/Level Designer Window")]
        public static void ShowWindow()
        {
            var win = GetWindow<MixedInitiativeEditorWindow>("Mixed-Initiative PCG");
            win.minSize = new Vector2(420, 620);
            win.Show();
        }

        public static void OpenForController(MixedInitiativeLevelController ctrl)
        {
            var win = GetWindow<MixedInitiativeEditorWindow>("Mixed-Initiative PCG");
            win.minSize = new Vector2(420, 620);
            win._controller = ctrl;
            if (ctrl != null && ctrl.currentMap != null)
            {
                win._resizeW = ctrl.currentMap.Width;
                win._resizeH = ctrl.currentMap.Height;
            }
            win.Show();
            win.Repaint();
        }

        private void OnEnable()
        {
            SceneView.duringSceneGui += OnSceneGUI;
            Undo.undoRedoPerformed += OnUndoRedoPerformed;
            TryAutoFindController();
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= OnSceneGUI;
            Undo.undoRedoPerformed -= OnUndoRedoPerformed;
        }

        private void OnUndoRedoPerformed()
        {
            if (_controller != null)
            {
                _controller.RejectProposals();
                _controller.ReevaluateCurrentMap();
                _controller.RenderToTilemap();
                SceneView.RepaintAll();
                Repaint();
            }
        }

        private void TryAutoFindController()
        {
            if (_controller == null)
            {
                #if UNITY_2023_1_OR_NEWER
                _controller = FindFirstObjectByType<MixedInitiativeLevelController>();
#else
                _controller = FindObjectOfType<MixedInitiativeLevelController>();
#endif
                if (_controller != null && _controller.currentMap != null)
                {
                    _resizeW = _controller.currentMap.Width;
                    _resizeH = _controller.currentMap.Height;
                }
            }
        }

        private void OnGUI()
        {
            TryAutoFindController();
            _scrollPos = EditorGUILayout.BeginScrollView(_scrollPos);

            DrawHeader();

            if (_controller == null)
            {
                EditorGUILayout.HelpBox(
                    "No se encontró un MixedInitiativeLevelController en la escena actual.\n" +
                    "Puedes crear una escena completa con Tilemap, dos paletas y mapas de ejemplo en 1 clic.",
                    MessageType.Warning);

                if (GUILayout.Button("Crear Escena y Assets de Ejemplo (1 Clic)", GUILayout.Height(36)))
                {
                    MixedInitiativeSetupUtility.CreateSampleSetup();
                    TryAutoFindController();
                }

                EditorGUILayout.EndScrollView();
                return;
            }

            DrawResourcesAndTrainingSection();
            EditorGUILayout.Space(6);
            DrawSceneEditingSection();
            EditorGUILayout.Space(6);
            DrawGenerationAndOptimizationSection();
            EditorGUILayout.Space(6);
            DrawHeuristicsAndComparisonSection();
            EditorGUILayout.Space(6);
            DrawPlaytestSection();

            EditorGUILayout.EndScrollView();
        }

        private void DrawHeader()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            GUILayout.Label("PCG Iniciativa Mixta — Plataformas 2D (Tilemap)", EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Setup Ejemplo", EditorStyles.toolbarButton, GUILayout.Width(100)))
            {
                MixedInitiativeSetupUtility.CreateSampleSetup();
                TryAutoFindController();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4);
            var newCtrl = (MixedInitiativeLevelController)EditorGUILayout.ObjectField(
                "Controlador de Escena", _controller, typeof(MixedInitiativeLevelController), true);
            if (newCtrl != _controller)
            {
                _controller = newCtrl;
                if (_controller != null && _controller.currentMap != null)
                {
                    _resizeW = _controller.currentMap.Width;
                    _resizeH = _controller.currentMap.Height;
                }
            }

            if (_controller != null && !string.IsNullOrEmpty(_controller.lastStatusMessage))
            {
                EditorGUILayout.HelpBox(
                    _controller.lastStatusMessage,
                    _controller.lastStatusIsError ? MessageType.Error : MessageType.Info);
            }
        }

        private void DrawResourcesAndTrainingSection()
        {
            EditorGUILayout.BeginVertical("box");
            GUILayout.Label("1. Recursos Visuales y Matrices de Entrenamiento", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            _controller.targetTilemap = (UnityEngine.Tilemaps.Tilemap)EditorGUILayout.ObjectField(
                "Tilemap 2D", _controller.targetTilemap, typeof(UnityEngine.Tilemaps.Tilemap), true);

            var newPalette = (PlatformerTilePalette)EditorGUILayout.ObjectField(
                "Paleta de Tiles", _controller.tilePalette, typeof(PlatformerTilePalette), false);

            if (newPalette != _controller.tilePalette)
            {
                Undo.RecordObject(_controller, "Cambiar Paleta de Tiles");
                _controller.tilePalette = newPalette;
                _controller.RenderToTilemap();
                _controller.ReevaluateCurrentMap();
                EditorUtility.SetDirty(_controller);
            }

            // Lista editable de mapas de entrenamiento sin salir de la ventana
            SerializedObject so = new SerializedObject(_controller);
            SerializedProperty propMaps = so.FindProperty("trainingMaps");
            EditorGUILayout.PropertyField(propMaps, new GUIContent("Mapas de Entrenamiento"), true);
            if (so.ApplyModifiedProperties())
            {
                EditorUtility.SetDirty(_controller);
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Entrenar Modelos (WFC + Markov)", GUILayout.Height(28)))
            {
                _controller.TrainModels();
                SceneView.RepaintAll();
            }
            if (GUILayout.Button("Refrescar Tilemap", GUILayout.Height(28), GUILayout.Width(130)))
            {
                if (_controller.tilePalette != null) _controller.tilePalette.InvalidateCache();
                _controller.RenderToTilemap();
                _controller.ReevaluateCurrentMap();
                SceneView.RepaintAll();
            }
            EditorGUILayout.EndHorizontal();

            // Dimensiones del mapa
            EditorGUILayout.Space(4);
            EditorGUILayout.BeginHorizontal();
            _resizeW = EditorGUILayout.IntField("Ancho", _resizeW);
            _resizeH = EditorGUILayout.IntField("Alto", _resizeH);
            if (GUILayout.Button("Redimensionar", GUILayout.Width(110)))
            {
                Undo.RecordObject(_controller, "Redimensionar Mapa");
                _controller.ResizeMap(_resizeW, _resizeH);
                EditorUtility.SetDirty(_controller);
                SceneView.RepaintAll();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndVertical();
        }

        private void DrawSceneEditingSection()
        {
            EditorGUILayout.BeginVertical("box");
            GUILayout.Label("2. Edición Manual, Protección y Selección en Scene View", EditorStyles.boldLabel);

            string[] modeLabels = { "Navegar", "Pintar Tile", "Proteger/Fijar", "Región (Rect)", "Región (Pincel)" };
            _toolMode = (SceneToolMode)GUILayout.Toolbar((int)_toolMode, modeLabels);

            if (_toolMode == SceneToolMode.PaintTile && _controller.tilePalette != null)
            {
                EditorGUILayout.Space(4);
                _autoProtectManualEdits = EditorGUILayout.ToggleLeft(
                    "Proteger automáticamente las celdas editadas manualmente", _autoProtectManualEdits);

                GUILayout.Label("Selecciona el tile para pintar (Click / Arrastrar en Scene View):", EditorStyles.miniLabel);
                EditorGUILayout.BeginHorizontal();
                foreach (var tileDef in _controller.tilePalette.tiles)
                {
                    if (tileDef == null) continue;
                    Color prevBg = GUI.backgroundColor;
                    GUI.backgroundColor = (tileDef.id == _selectedPaintTileId) ? Color.green : tileDef.editorColor;
                    if (GUILayout.Button($"{tileDef.displayName}\n[{tileDef.SymbolChar}]", GUILayout.Height(36)))
                    {
                        _selectedPaintTileId = tileDef.id;
                    }
                    GUI.backgroundColor = prevBg;
                }
                EditorGUILayout.EndHorizontal();
            }
            else if (_toolMode == SceneToolMode.ProtectCells)
            {
                EditorGUILayout.Space(4);
                EditorGUILayout.BeginHorizontal();
                _protectBrushValue = GUILayout.Toggle(_protectBrushValue, "Modo Bloquear (Rojo)", "Button");
                _protectBrushValue = !GUILayout.Toggle(!_protectBrushValue, "Modo Desbloquear", "Button");
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.HelpBox("Haz click o arrastra en la Scene View para fijar/desbloquear celdas. (Shift invierte el pincel).", MessageType.None);
            }
            else if (_toolMode == SceneToolMode.SelectRegionRect || _toolMode == SceneToolMode.SelectRegionBrush)
            {
                EditorGUILayout.Space(4);
                EditorGUILayout.HelpBox(
                    _toolMode == SceneToolMode.SelectRegionRect
                        ? "Arrastra un rectángulo en la Scene View para definir la región a regenerar (cian). Mantén Shift para sumar o Ctrl para restar."
                        : "Pinta las celdas que deseas regenerar (cian). Mantén Ctrl para deseleccionar.",
                    MessageType.None);
            }

            EditorGUILayout.Space(4);
            int selCount = _controller.currentMap.CountSelectedCells();
            int protCount = _controller.currentMap.CountProtectedCells();
            GUILayout.Label($"Estado del mapa ({_controller.currentMap.Width}x{_controller.currentMap.Height}):  Protegidas: {protCount}  |  Región seleccionada: {selCount}", EditorStyles.miniBoldLabel);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Proteger Selección"))
            {
                Undo.RecordObject(_controller, "Proteger Región Seleccionada");
                _controller.currentMap.ProtectSelectedRegion(true);
                EditorUtility.SetDirty(_controller);
                SceneView.RepaintAll();
            }
            if (GUILayout.Button("Desproteger Selección"))
            {
                Undo.RecordObject(_controller, "Desproteger Región Seleccionada");
                _controller.currentMap.ProtectSelectedRegion(false);
                EditorUtility.SetDirty(_controller);
                SceneView.RepaintAll();
            }
            if (GUILayout.Button("Limpiar Selección"))
            {
                Undo.RecordObject(_controller, "Limpiar Selección");
                _controller.currentMap.ClearSelection();
                EditorUtility.SetDirty(_controller);
                SceneView.RepaintAll();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Quitar Todas las Protecciones"))
            {
                Undo.RecordObject(_controller, "Quitar Protecciones");
                _controller.currentMap.ClearProtections();
                EditorUtility.SetDirty(_controller);
                SceneView.RepaintAll();
            }
            if (GUILayout.Button("Vaciar Celdas No Protegidas"))
            {
                Undo.RecordObject(_controller, "Vaciar Mapa");
                _controller.ClearMapToAir(false);
                EditorUtility.SetDirty(_controller);
                SceneView.RepaintAll();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            _showGridOverlay = EditorGUILayout.ToggleLeft("Mostrar grilla y overlays", _showGridOverlay);
            _showDiffOverlay = EditorGUILayout.ToggleLeft("Resaltar cambios de propuesta", _showDiffOverlay);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndVertical();
        }

        private void DrawGenerationAndOptimizationSection()
        {
            EditorGUILayout.BeginVertical("box");
            GUILayout.Label("3. Generación (WFC / Markov) y Optimización por Heurísticas", EditorStyles.boldLabel);

            _selectedAlgorithm = (AlgorithmType)EditorGUILayout.EnumPopup("Algoritmo Activo", _selectedAlgorithm);

            string[] scopeLabels = { "Mapa Completo (respeta protegidas)", "Solo Región Seleccionada (Parcial)" };
            _partialRegionOnly = GUILayout.Toolbar(_partialRegionOnly ? 1 : 0, scopeLabels) == 1;

            EditorGUILayout.BeginHorizontal();
            _randomizeSeed = EditorGUILayout.ToggleLeft("Semilla aleatoria", _randomizeSeed, GUILayout.Width(135));
            GUI.enabled = !_randomizeSeed;
            _manualSeed = EditorGUILayout.IntField("Semilla", _manualSeed);
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();

            _candidateCount = EditorGUILayout.IntSlider("Propuestas a evaluar (N)", _candidateCount, 1, 25);

            // Parámetros específicos del algoritmo activo
            if (_selectedAlgorithm == AlgorithmType.WFC)
            {
                _controller.wfcSettings.useBorderConstraints = EditorGUILayout.Toggle("Restricciones de borde", _controller.wfcSettings.useBorderConstraints);
                _controller.wfcSettings.maxBacktracks = EditorGUILayout.IntSlider("Máx. Backtracks", _controller.wfcSettings.maxBacktracks, 0, 400);
                _controller.wfcSettings.maxRestarts = EditorGUILayout.IntSlider("Máx. Reinicios", _controller.wfcSettings.maxRestarts, 1, 25);
                _controller.wfcSettings.weightExponent = EditorGUILayout.Slider("Exponente de pesos", _controller.wfcSettings.weightExponent, 0.2f, 1.5f);
            }
            else
            {
                _controller.markovSettings.traversalOrder = (MarkovTraversalOrder)EditorGUILayout.EnumPopup("Orden de recorrido", _controller.markovSettings.traversalOrder);
                _controller.markovSettings.conditionOnFixedForwardNeighbors = EditorGUILayout.Toggle("Condicionar bordes fijos", _controller.markovSettings.conditionOnFixedForwardNeighbors);
                _controller.markovSettings.strictBoundaryCompatibility = EditorGUILayout.Toggle("Bordes estrictos (sin backoff)", _controller.markovSettings.strictBoundaryCompatibility);
                _controller.markovSettings.temperature = EditorGUILayout.Slider("Temperatura", _controller.markovSettings.temperature, 0.3f, 2.0f);
                _controller.markovSettings.laplaceSmoothing = EditorGUILayout.Slider("Suavizado Laplace", _controller.markovSettings.laplaceSmoothing, 0f, 0.2f);
            }

            EditorGUILayout.Space(4);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button($"Generar Mapa Inicial ({_selectedAlgorithm})", GUILayout.Height(32)))
            {
                int seed = _randomizeSeed ? UnityEngine.Random.Range(1, 999999) : _manualSeed;
                _manualSeed = seed;
                Undo.RecordObject(_controller, "Generar Mapa Inicial");
                _controller.GenerateInitialMap(_selectedAlgorithm, seed);
                EditorUtility.SetDirty(_controller);
                SceneView.RepaintAll();
            }

            Color prevColor = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.45f, 0.85f, 1f);
            if (GUILayout.Button($"Proponer y Optimizar ({_candidateCount})", GUILayout.Height(32)))
            {
                int seed = _randomizeSeed ? UnityEngine.Random.Range(1, 999999) : _manualSeed;
                _manualSeed = seed;
                _controller.GenerateOptimizedProposals(_selectedAlgorithm, _partialRegionOnly, _candidateCount, seed);
                SceneView.RepaintAll();
            }
            GUI.backgroundColor = prevColor;
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndVertical();
        }

        private void DrawHeuristicsAndComparisonSection()
        {
            EditorGUILayout.BeginVertical("box");
            GUILayout.Label("4. Heurísticas y Comparativa (Antes vs. Después)", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            _controller.heuristicWeights.playabilityWeight = EditorGUILayout.Slider("Peso H1: Jugabilidad (BFS)", _controller.heuristicWeights.playabilityWeight, 0f, 3f);
            _controller.heuristicWeights.verticalityChallengeWeight = EditorGUILayout.Slider("Peso H2: Desafío y Verticalidad", _controller.heuristicWeights.verticalityChallengeWeight, 0f, 3f);
            _controller.heuristicWeights.balanceRewardWeight = EditorGUILayout.Slider("Peso H3: Balance y Recompensas", _controller.heuristicWeights.balanceRewardWeight, 0f, 3f);
            if (EditorGUI.EndChangeCheck())
            {
                _controller.ReevaluateCurrentMap();
            }

            if (!_controller.hasBaselineEvaluation)
                _controller.ReevaluateCurrentMap();

            var baseEval = _controller.baselineEvaluation;

            EditorGUILayout.Space(4);
            if (!_controller.IsPreviewingProposal)
            {
                GUILayout.Label("Evaluación del Mapa Actual:", EditorStyles.miniBoldLabel);
                DrawMetricRow("Puntaje Global", baseEval.totalScore, null);
                DrawMetricRow("H1. Jugabilidad / Accesibilidad", baseEval.playabilityScore, null);
                DrawMetricRow("H2. Desafío y Verticalidad", baseEval.verticalityChallengeScore, null);
                DrawMetricRow("H3. Balance y Recompensas", baseEval.balanceRewardScore, null);

                GUILayout.Label(
                    $"Detalle: Avance horizontal {baseEval.horizontalReachRatio * 100f:F0}% | Pisables alc.: {baseEval.reachableStandableCells}/{baseEval.totalStandableCells} | Monedas alc.: {baseEval.reachableCollectibles}/{baseEval.totalCollectibles} | Peligros: {baseEval.hazardRatio * 100f:F1}%",
                    EditorStyles.wordWrappedMiniLabel);
            }
            else
            {
                var prop = _controller.ActiveProposal;
                GUILayout.Label($"Propuestas Recomendadas ({_controller.activeProposals.Count} candidatas ordenadas por puntaje):", EditorStyles.miniBoldLabel);

                // Selector rápido del Top-5 propuestas
                int showCount = Mathf.Min(5, _controller.activeProposals.Count);
                EditorGUILayout.BeginHorizontal();
                for (int i = 0; i < showCount; i++)
                {
                    var cand = _controller.activeProposals[i];
                    Color prev = GUI.backgroundColor;
                    GUI.backgroundColor = (i == _controller.selectedProposalIndex) ? Color.cyan : Color.white;
                    string sign = cand.deltaTotalScore >= 0 ? "+" : "";
                    if (GUILayout.Button($"#{cand.rank}\n{cand.evaluation.totalScore * 100f:F1}%\n({sign}{cand.deltaTotalScore * 100f:F1})", GUILayout.Height(44)))
                    {
                        _controller.SelectProposalForPreview(i);
                        SceneView.RepaintAll();
                    }
                    GUI.backgroundColor = prev;
                }
                EditorGUILayout.EndHorizontal();

                EditorGUILayout.Space(4);
                GUILayout.Label($"Comparativa Antes vs. Propuesta #{prop.rank} ({prop.algorithm}, semilla {prop.seed}, {prop.modifiedCellsCount} celdas cambiadas):", EditorStyles.miniBoldLabel);

                DrawMetricRow("Puntaje Global", baseEval.totalScore, prop.evaluation.totalScore);
                DrawMetricRow("H1. Jugabilidad / Accesibilidad", baseEval.playabilityScore, prop.evaluation.playabilityScore);
                DrawMetricRow("H2. Desafío y Verticalidad", baseEval.verticalityChallengeScore, prop.evaluation.verticalityChallengeScore);
                DrawMetricRow("H3. Balance y Recompensas", baseEval.balanceRewardScore, prop.evaluation.balanceRewardScore);

                GUILayout.Label(
                    $"Propuesta -> Avance H: {prop.evaluation.horizontalReachRatio * 100f:F0}% | Pisables alc.: {prop.evaluation.reachableStandableCells}/{prop.evaluation.totalStandableCells} | Monedas alc.: {prop.evaluation.reachableCollectibles}/{prop.evaluation.totalCollectibles}",
                    EditorStyles.wordWrappedMiniLabel);

                EditorGUILayout.Space(6);
                EditorGUILayout.BeginHorizontal();
                Color oldBg = GUI.backgroundColor;

                GUI.backgroundColor = new Color(0.45f, 0.95f, 0.55f);
                if (GUILayout.Button("✓ Aceptar Propuesta", GUILayout.Height(34)))
                {
                    Undo.RecordObject(_controller, "Aceptar Propuesta PCG");
                    _controller.AcceptActiveProposal();
                    EditorUtility.SetDirty(_controller);
                    SceneView.RepaintAll();
                }

                GUI.backgroundColor = new Color(1f, 0.5f, 0.5f);
                if (GUILayout.Button("✕ Rechazar Propuesta", GUILayout.Height(34)))
                {
                    _controller.RejectProposals();
                    SceneView.RepaintAll();
                }

                GUI.backgroundColor = oldBg;
                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawPlaytestSection()
        {
            EditorGUILayout.BeginVertical("box");
            GUILayout.Label("5. Prueba Jugable (Play Mode — Personaje 2D + TilemapCollider2D)", EditorStyles.boldLabel);

            var manager = _controller.GetComponent<PlatformerPlaytestManager>();
            if (manager == null || manager.player == null)
            {
                EditorGUILayout.HelpBox(
                    "Agrega automáticamente el personaje 2D, las capas TilemapCollider2D (sólidos + plataformas one-way) y la cámara de seguimiento.",
                    MessageType.Info);

                if (GUILayout.Button("Configurar Jugador 2D y Colisiones", GUILayout.Height(30)))
                {
                    MixedInitiativeSetupUtility.CreateOrUpdatePlaytestSetup(_controller);
                    SceneView.RepaintAll();
                }
            }
            else
            {
                GUILayout.Label(
                    $"Física sincronizada con H1 (BFS): Salto máx. {_controller.heuristicWeights.maxJumpHeight} tiles | Alcance {_controller.heuristicWeights.maxJumpDistance} tiles",
                    EditorStyles.miniLabel);

                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Sincronizar Colisiones y Spawn", GUILayout.Height(28)))
                {
                    manager.SyncCollidersFromGrid(_controller.currentMap);
                    manager.RepositionPlayerToSpawn();
                    SceneView.RepaintAll();
                }

                Color prevBg = GUI.backgroundColor;
                GUI.backgroundColor = EditorApplication.isPlaying
                    ? new Color(1f, 0.45f, 0.45f)
                    : new Color(0.45f, 0.95f, 0.55f);

                string playLabel = EditorApplication.isPlaying ? "■ Detener Prueba" : "▶ Probar Nivel (Play)";
                if (GUILayout.Button(playLabel, GUILayout.Height(28)))
                {
                    if (!EditorApplication.isPlaying)
                    {
                        if (_controller.IsPreviewingProposal)
                            _controller.RejectProposals();
                        manager.SyncCollidersFromGrid(_controller.currentMap);
                        manager.RepositionPlayerToSpawn();
                    }
                    EditorApplication.isPlaying = !EditorApplication.isPlaying;
                }
                GUI.backgroundColor = prevBg;
                EditorGUILayout.EndHorizontal();

                GUILayout.Label("Controles en Play Mode: A/D o Flechas (Mover) | Espacio/W (Saltar) | S/Abajo (Bajar plataforma) | R (Reiniciar)", EditorStyles.wordWrappedMiniLabel);
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawMetricRow(string label, float beforeVal, float? afterVal)
        {
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(190));

            if (!afterVal.HasValue)
            {
                Rect r = GUILayoutUtility.GetRect(120, 18);
                EditorGUI.ProgressBar(r, beforeVal, $"{beforeVal * 100f:F1}%");
            }
            else
            {
                float after = afterVal.Value;
                float delta = after - beforeVal;
                string sign = delta >= 0 ? "+" : "";

                GUILayout.Label($"{beforeVal * 100f:F1}%  →  {after * 100f:F1}%", GUILayout.Width(120));

                var style = new GUIStyle(EditorStyles.boldLabel);
                style.normal.textColor = delta > 0.001f
                    ? new Color(0.2f, 0.8f, 0.3f)
                    : (delta < -0.001f ? new Color(0.95f, 0.35f, 0.35f) : Color.gray);

                GUILayout.Label($"({sign}{delta * 100f:F1}%)", style);
            }

            EditorGUILayout.EndHorizontal();
        }

        // =========================================================================
        // INTERACCIÓN DIRECTA EN SCENE VIEW (Handles + OnSceneGUI)
        // =========================================================================
        private void OnSceneGUI(SceneView sceneView)
        {
            if (_controller == null || _controller.targetTilemap == null || _controller.currentMap == null)
                return;

            if (_showGridOverlay)
                DrawGridAndOverlays();

            if (_toolMode == SceneToolMode.Navigate)
                return;

            Event e = Event.current;
            int controlId = GUIUtility.GetControlID(FocusType.Passive);

            // Convertir posición del mouse a celda del Tilemap
            if (!TryGetMouseCell(e.mousePosition, out Vector2Int cell))
                return;

            // Resaltar celda bajo el cursor
            DrawCellBox(cell.x, cell.y, new Color(1f, 1f, 0.2f, 0.25f), Color.yellow);

            if (e.type == EventType.Layout)
            {
                HandleUtility.AddDefaultControl(controlId);
            }

            if (e.button == 0 && !e.alt)
            {
                if (_toolMode == SceneToolMode.PaintTile && !e.alt)
                {
                    if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && _controller.currentMap.InBounds(cell.x, cell.y))
                    {
                        Undo.RecordObject(_controller, "Pintar Tile Manual");
                        _controller.ApplyManualTileEdit(cell.x, cell.y, _selectedPaintTileId, _autoProtectManualEdits);
                        EditorUtility.SetDirty(_controller);
                        e.Use();
                        Repaint();
                    }
                }
                else if (_toolMode == SceneToolMode.ProtectCells && !e.alt)
                {
                    if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && _controller.currentMap.InBounds(cell.x, cell.y))
                    {
                        bool val = e.shift ? !_protectBrushValue : _protectBrushValue;
                        Undo.RecordObject(_controller, "Modificar Protección de Celda");
                        _controller.currentMap.SetProtected(cell.x, cell.y, val);
                        EditorUtility.SetDirty(_controller);
                        e.Use();
                        Repaint();
                    }
                }
                else if (_toolMode == SceneToolMode.SelectRegionBrush)
                {
                    if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && _controller.currentMap.InBounds(cell.x, cell.y))
                    {
                        bool val = !e.control;
                        Undo.RecordObject(_controller, "Seleccionar Región (Pincel)");
                        _controller.currentMap.SetSelected(cell.x, cell.y, val);
                        EditorUtility.SetDirty(_controller);
                        e.Use();
                        Repaint();
                    }
                }
                else if (_toolMode == SceneToolMode.SelectRegionRect)
                {
                    if (e.type == EventType.MouseDown && e.button == 0)
                    {
                        _isDraggingRect = true;
                        _rectStartCell = ClampToGrid(cell);
                        _rectCurrentCell = _rectStartCell;
                        e.Use();
                    }
                    else if (e.type == EventType.MouseDrag && _isDraggingRect)
                    {
                        _rectCurrentCell = ClampToGrid(cell);
                        e.Use();
                        sceneView.Repaint();
                    }
                    else if (e.type == EventType.MouseUp && _isDraggingRect)
                    {
                        _rectCurrentCell = ClampToGrid(cell);
                        _isDraggingRect = false;

                        Undo.RecordObject(_controller, "Seleccionar Región Rectangular");
                        if (!e.shift && !e.control)
                            _controller.currentMap.ClearSelection();

                        bool selectValue = !e.control;
                        int minX = Mathf.Min(_rectStartCell.x, _rectCurrentCell.x);
                        int maxX = Mathf.Max(_rectStartCell.x, _rectCurrentCell.x);
                        int minY = Mathf.Min(_rectStartCell.y, _rectCurrentCell.y);
                        int maxY = Mathf.Max(_rectStartCell.y, _rectCurrentCell.y);

                        for (int x = minX; x <= maxX; x++)
                            for (int y = minY; y <= maxY; y++)
                                _controller.currentMap.SetSelected(x, y, selectValue);

                        EditorUtility.SetDirty(_controller);
                        e.Use();
                        Repaint();
                    }
                }
            }

            if (_isDraggingRect)
                DrawDragPreviewRect(_rectStartCell, _rectCurrentCell);

            if (e.type == EventType.MouseMove)
                sceneView.Repaint();
        }

        private void DrawGridAndOverlays()
        {
            var tm = _controller.targetTilemap;
            var map = _controller.currentMap;
            int w = map.Width;
            int h = map.Height;

            // Grilla base
            Handles.color = new Color(1f, 1f, 1f, 0.22f);
            for (int x = 0; x <= w; x++)
            {
                Vector3 a = tm.CellToWorld(new Vector3Int(x, 0, 0));
                Vector3 b = tm.CellToWorld(new Vector3Int(x, h, 0));
                Handles.DrawLine(a, b);
            }
            for (int y = 0; y <= h; y++)
            {
                Vector3 a = tm.CellToWorld(new Vector3Int(0, y, 0));
                Vector3 b = tm.CellToWorld(new Vector3Int(w, y, 0));
                Handles.DrawLine(a, b);
            }

            // Celdas seleccionadas (Cian) y protegidas (Rojo/Naranja con diagonal)
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (map.IsSelected(x, y))
                    {
                        DrawCellBox(x, y, new Color(0f, 0.85f, 1f, 0.18f), new Color(0f, 0.9f, 1f, 0.85f));
                    }

                    if (map.IsProtected(x, y))
                    {
                        DrawCellBox(x, y, new Color(1f, 0.25f, 0.15f, 0.24f), new Color(1f, 0.3f, 0.2f, 0.95f));
                        // Diagonal indicadora de bloqueo
                        Vector3 p0 = tm.CellToWorld(new Vector3Int(x, y, 0));
                        Vector3 p1 = tm.CellToWorld(new Vector3Int(x + 1, y + 1, 0));
                        Handles.color = new Color(1f, 0.35f, 0.25f, 0.85f);
                        Handles.DrawLine(p0, p1);
                    }
                }
            }

            // Resaltar cambios de la propuesta activa en verde
            if (_showDiffOverlay && _controller.IsPreviewingProposal)
            {
                var diffs = map.GetDifferentCells(_controller.ActiveProposal.grid);
                foreach (var c in diffs)
                {
                    DrawCellBox(c.x, c.y, new Color(0.2f, 1f, 0.35f, 0.16f), new Color(0.2f, 1f, 0.4f, 0.95f));
                }
            }

            // Resaltar celda en conflicto (Magenta brillante)
            if (_controller.hasConflictCell && map.InBounds(_controller.lastConflictCell.x, _controller.lastConflictCell.y))
            {
                var cc = _controller.lastConflictCell;
                DrawCellBox(cc.x, cc.y, new Color(1f, 0f, 0.9f, 0.4f), Color.magenta);
                Vector3 center = tm.GetCellCenterWorld(new Vector3Int(cc.x, cc.y, 0));
                Handles.Label(center + Vector3.up * 0.6f, $"CONFLICTO ({cc.x},{cc.y})", EditorStyles.whiteBoldLabel);
            }
        }

        private void DrawDragPreviewRect(Vector2Int a, Vector2Int b)
        {
            int minX = Mathf.Min(a.x, b.x);
            int maxX = Mathf.Max(a.x, b.x);
            int minY = Mathf.Min(a.y, b.y);
            int maxY = Mathf.Max(a.y, b.y);

            var tm = _controller.targetTilemap;
            Vector3 p0 = tm.CellToWorld(new Vector3Int(minX, minY, 0));
            Vector3 p1 = tm.CellToWorld(new Vector3Int(maxX + 1, minY, 0));
            Vector3 p2 = tm.CellToWorld(new Vector3Int(maxX + 1, maxY + 1, 0));
            Vector3 p3 = tm.CellToWorld(new Vector3Int(minX, maxY + 1, 0));

            Handles.DrawSolidRectangleWithOutline(new[] { p0, p1, p2, p3 }, new Color(0f, 0.9f, 1f, 0.15f), Color.cyan);
        }

        private void DrawCellBox(int x, int y, Color fill, Color outline)
        {
            var tm = _controller.targetTilemap;
            Vector3 p0 = tm.CellToWorld(new Vector3Int(x, y, 0));
            Vector3 p1 = tm.CellToWorld(new Vector3Int(x + 1, y, 0));
            Vector3 p2 = tm.CellToWorld(new Vector3Int(x + 1, y + 1, 0));
            Vector3 p3 = tm.CellToWorld(new Vector3Int(x, y + 1, 0));

            Handles.DrawSolidRectangleWithOutline(new[] { p0, p1, p2, p3 }, fill, outline);
        }

        private bool TryGetMouseCell(Vector2 mousePos, out Vector2Int cell)
        {
            cell = Vector2Int.zero;
            Ray ray = HandleUtility.GUIPointToWorldRay(mousePos);
            Plane plane = new Plane(Vector3.forward, _controller.targetTilemap.transform.position);
            if (!plane.Raycast(ray, out float dist))
                return false;

            Vector3 worldPoint = ray.GetPoint(dist);
            Vector3Int cell3 = _controller.targetTilemap.WorldToCell(worldPoint);
            cell = new Vector2Int(cell3.x, cell3.y);
            return true;
        }

        private Vector2Int ClampToGrid(Vector2Int c)
        {
            return new Vector2Int(
                Mathf.Clamp(c.x, 0, _controller.currentMap.Width - 1),
                Mathf.Clamp(c.y, 0, _controller.currentMap.Height - 1));
        }
    }
}
