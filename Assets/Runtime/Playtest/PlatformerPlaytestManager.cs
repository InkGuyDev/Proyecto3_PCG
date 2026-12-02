using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using MixedInitiativePCG.Controller;
using MixedInitiativePCG.Data;

namespace MixedInitiativePCG.Playtest
{
    /// <summary>
    /// Administra la capa física (TilemapCollider2D para sólidos y PlatformEffector2D para plataformas one-way),
    /// el punto de aparición (spawn) y el estado de la sesión de prueba en Play Mode (monedas, muertes, meta).
    /// Mantiene el mapa editable del editor completamente intacto al salir de Play Mode.
    /// </summary>
    [ExecuteAlways]
    public class PlatformerPlaytestManager : MonoBehaviour
    {
        [Header("Referencias")]
        public MixedInitiativeLevelController controller;
        public Tilemap solidColliderTilemap;
        public Tilemap platformColliderTilemap;
        public PlatformerPlayer2D player;

        [Header("Opciones de Prueba")]
        public bool autoSyncOnMapRender = true;
        public bool showPlaytestHUD = true;

        // Estado de sesión en Play Mode (no persiste en el mapa del editor)
        [NonSerialized] public int collectedCoinsCount;
        [NonSerialized] public int totalCoinsInLevel;
        [NonSerialized] public int deathsCount;
        [NonSerialized] public float elapsedTime;
        [NonSerialized] public bool levelCompleted;

        private readonly HashSet<Vector2Int> _collectedCells = new HashSet<Vector2Int>();
        private Tile _runtimeColliderTile;

        private void OnEnable()
        {
            if (controller == null)
                controller = GetComponent<MixedInitiativeLevelController>();

            if (controller != null)
            {
                controller.OnMapRendered -= HandleMapRendered;
                controller.OnMapRendered += HandleMapRendered;
            }
        }

        private void OnDisable()
        {
            if (controller != null)
                controller.OnMapRendered -= HandleMapRendered;
        }

        private void Start()
        {
            if (!Application.isPlaying) return;

            if (controller == null)
                controller = GetComponent<MixedInitiativeLevelController>();

            if (controller != null)
            {
                EnsureColliderTilemaps();
                SyncCollidersFromGrid(controller.currentMap);
                ResetPlaySession();
            }
        }

        private void Update()
        {
            if (!Application.isPlaying || levelCompleted) return;
            elapsedTime += Time.deltaTime;
        }

        private void HandleMapRendered(MapGrid grid)
        {
            if (!autoSyncOnMapRender || Application.isPlaying) return;
            SyncCollidersFromGrid(grid);
        }

        public TilemapCollider2D GetPlatformTilemapCollider()
        {
            return platformColliderTilemap != null
                ? platformColliderTilemap.GetComponent<TilemapCollider2D>()
                : null;
        }

        public void EnsureColliderTilemaps()
        {
            if (solidColliderTilemap == null)
            {
                Transform existing = transform.Find("SolidColliderTilemap");
                if (existing != null)
                    solidColliderTilemap = existing.GetComponent<Tilemap>();

                if (solidColliderTilemap == null)
                {
                    var go = new GameObject("SolidColliderTilemap");
                    go.transform.SetParent(transform, false);
                    solidColliderTilemap = go.AddComponent<Tilemap>();
                    go.AddComponent<TilemapCollider2D>();
                }
            }
            else if (solidColliderTilemap.GetComponent<TilemapCollider2D>() == null)
            {
                solidColliderTilemap.gameObject.AddComponent<TilemapCollider2D>();
            }

            if (platformColliderTilemap == null)
            {
                Transform existing = transform.Find("PlatformColliderTilemap");
                if (existing != null)
                    platformColliderTilemap = existing.GetComponent<Tilemap>();

                if (platformColliderTilemap == null)
                {
                    var go = new GameObject("PlatformColliderTilemap");
                    go.transform.SetParent(transform, false);
                    platformColliderTilemap = go.AddComponent<Tilemap>();
                    var col = go.AddComponent<TilemapCollider2D>();
                    col.usedByEffector = true;
                    var effector = go.AddComponent<PlatformEffector2D>();
                    effector.useOneWay = true;
                    effector.surfaceArc = 160f;
                    effector.useColliderMask = false;
                }
            }
            else
            {
                var col = platformColliderTilemap.GetComponent<TilemapCollider2D>();
                if (col == null) col = platformColliderTilemap.gameObject.AddComponent<TilemapCollider2D>();
                col.usedByEffector = true;

                var effector = platformColliderTilemap.GetComponent<PlatformEffector2D>();
                if (effector == null) effector = platformColliderTilemap.gameObject.AddComponent<PlatformEffector2D>();
                effector.useOneWay = true;
                effector.surfaceArc = 160f;
                effector.useColliderMask = false;
            }
        }

        private Tile GetOrCreateColliderTile()
        {
            if (_runtimeColliderTile != null) return _runtimeColliderTile;

            _runtimeColliderTile = ScriptableObject.CreateInstance<Tile>();
            _runtimeColliderTile.name = "RuntimeGridColliderTile";
            _runtimeColliderTile.hideFlags = HideFlags.DontSave;
            _runtimeColliderTile.colliderType = Tile.ColliderType.Grid;
            _runtimeColliderTile.sprite = Sprite.Create(
                Texture2D.whiteTexture,
                new Rect(0, 0, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height),
                new Vector2(0.5f, 0.5f),
                Texture2D.whiteTexture.width);

            return _runtimeColliderTile;
        }

        /// <summary>
        /// Sincroniza TilemapCollider2D (Sólidos y Plataformas One-Way) a partir del MapGrid actual.
        /// Garantiza colisiones exactas incluso si el usuario cambia de paleta o usa sprites propios.
        /// </summary>
        public void SyncCollidersFromGrid(MapGrid overrideGrid = null)
        {
            if (controller == null || controller.tilePalette == null) return;

            MapGrid grid = overrideGrid ?? controller.currentMap;
            if (grid == null) return;

            EnsureColliderTilemaps();
            Tile colliderTile = GetOrCreateColliderTile();

            solidColliderTilemap.ClearAllTiles();
            platformColliderTilemap.ClearAllTiles();

            for (int y = 0; y < grid.Height; y++)
            {
                for (int x = 0; x < grid.Width; x++)
                {
                    TileCategory cat = controller.tilePalette.GetCategory(grid.GetCell(x, y));
                    var pos = new Vector3Int(x, y, 0);

                    if (cat == TileCategory.Solid)
                        solidColliderTilemap.SetTile(pos, colliderTile);
                    else if (cat == TileCategory.Platform)
                        platformColliderTilemap.SetTile(pos, colliderTile);
                }
            }

            var solidCol = solidColliderTilemap.GetComponent<TilemapCollider2D>();
            if (solidCol != null) solidCol.ProcessTilemapChanges();

            var platCol = platformColliderTilemap.GetComponent<TilemapCollider2D>();
            if (platCol != null) platCol.ProcessTilemapChanges();
        }

        public Vector3 FindSpawnWorldPosition()
        {
            if (controller == null || controller.currentMap == null || controller.tilePalette == null || controller.targetTilemap == null)
                return new Vector3(1.5f, 3.5f, 0f);

            var grid = controller.currentMap;
            var pal = controller.tilePalette;

            // Buscar la primera celda pisable desde la izquierda (consistente con semillas BFS de H1)
            for (int x = 0; x < grid.Width; x++)
            {
                for (int y = 1; y < grid.Height; y++)
                {
                    TileCategory cur = pal.GetCategory(grid.GetCell(x, y));
                    TileCategory below = pal.GetCategory(grid.GetCell(x, y - 1));

                    bool passable = cur == TileCategory.Air || cur == TileCategory.Collectible || cur == TileCategory.Decoration;
                    bool support = below == TileCategory.Solid || below == TileCategory.Platform;

                    if (passable && support)
                    {
                        Vector3 center = controller.targetTilemap.GetCellCenterWorld(new Vector3Int(x, y, 0));
                        return new Vector3(center.x, center.y + 0.05f, 0f);
                    }
                }
            }

            return controller.targetTilemap.GetCellCenterWorld(new Vector3Int(1, Mathf.Min(grid.Height - 1, 3), 0));
        }

        public void RepositionPlayerToSpawn()
        {
            if (player == null)
            {
#if UNITY_2023_1_OR_NEWER
                player = FindFirstObjectByType<PlatformerPlayer2D>();
#else
                player = FindObjectOfType<PlatformerPlayer2D>();
#endif
            }
            if (player == null) return;

            player.TeleportToSpawn(FindSpawnWorldPosition());
        }

        public void ResetPlaySession()
        {
            _collectedCells.Clear();
            collectedCoinsCount = 0;
            deathsCount = 0;
            elapsedTime = 0f;
            levelCompleted = false;

            if (controller != null && controller.currentMap != null && controller.tilePalette != null)
            {
                controller.RenderToTilemap(controller.currentMap);
                SyncCollidersFromGrid(controller.currentMap);

                totalCoinsInLevel = 0;
                var grid = controller.currentMap;
                for (int y = 0; y < grid.Height; y++)
                {
                    for (int x = 0; x < grid.Width; x++)
                    {
                        if (controller.tilePalette.GetCategory(grid.GetCell(x, y)) == TileCategory.Collectible)
                            totalCoinsInLevel++;
                    }
                }
            }

            RepositionPlayerToSpawn();
        }

        public void RegisterDeathAndRespawn()
        {
            if (levelCompleted) return;
            deathsCount++;
            RepositionPlayerToSpawn();
        }

        public bool IsHazardAtCell(Vector2Int cell)
        {
            if (controller == null || controller.currentMap == null || controller.tilePalette == null)
                return false;
            if (!controller.currentMap.InBounds(cell.x, cell.y))
                return false;

            return controller.tilePalette.GetCategory(controller.currentMap.GetCell(cell.x, cell.y)) == TileCategory.Hazard;
        }

        public bool TryCollectCoinAtCell(Vector2Int cell)
        {
            if (controller == null || controller.currentMap == null || controller.tilePalette == null)
                return false;
            if (!controller.currentMap.InBounds(cell.x, cell.y))
                return false;
            if (_collectedCells.Contains(cell))
                return false;

            if (controller.tilePalette.GetCategory(controller.currentMap.GetCell(cell.x, cell.y)) == TileCategory.Collectible)
            {
                _collectedCells.Add(cell);
                collectedCoinsCount++;
                // Ocultar visualmente solo en el Tilemap en Play Mode (sin modificar currentMap)
                if (controller.targetTilemap != null)
                    controller.targetTilemap.SetTile(new Vector3Int(cell.x, cell.y, 0), null);
                return true;
            }
            return false;
        }

        public void CheckGoalReached(Vector2Int playerCell)
        {
            if (levelCompleted || controller == null || controller.currentMap == null) return;
            if (playerCell.x >= controller.currentMap.Width - 1 && !IsHazardAtCell(playerCell))
            {
                levelCompleted = true;
            }
        }

        private void OnGUI()
        {
            if (!Application.isPlaying || !showPlaytestHUD || controller == null) return;

            GUI.Box(new Rect(12, 12, 330, 88), "");
            GUILayout.BeginArea(new Rect(20, 16, 314, 80));
            GUILayout.Label($"<b>Prueba de Nivel 2D</b>  |  Monedas: {collectedCoinsCount}/{totalCoinsInLevel}  |  Caídas: {deathsCount}", new GUIStyle(GUI.skin.label) { richText = true });
            GUILayout.Label($"Tiempo: {elapsedTime:F1}s  |  Meta: llegar al borde derecho (x = {controller.currentMap.Width - 1})");
            GUILayout.Label("Controles: [A/D] Mover  [Espacio/W] Saltar  [S] Bajar  [R] Reiniciar");
            GUILayout.EndArea();

            if (levelCompleted)
            {
                Rect box = new Rect(Screen.width * 0.5f - 170, Screen.height * 0.5f - 65, 340, 130);
                GUI.Box(box, "");
                GUILayout.BeginArea(new Rect(box.x + 15, box.y + 15, box.width - 30, box.height - 30));
                GUILayout.Label("<b>¡NIVEL COMPLETADO!</b>", new GUIStyle(GUI.skin.label) { richText = true, fontSize = 18, alignment = TextAnchor.MiddleCenter });
                GUILayout.Space(4);
                GUILayout.Label($"Tiempo: {elapsedTime:F1}s  |  Monedas: {collectedCoinsCount}/{totalCoinsInLevel}  |  Caídas: {deathsCount}", new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter });
                GUILayout.Space(8);
                if (GUILayout.Button("Reiniciar Prueba (R)", GUILayout.Height(30)))
                {
                    ResetPlaySession();
                }
                GUILayout.EndArea();
            }
        }
    }
}
