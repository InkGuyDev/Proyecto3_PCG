using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;
using MixedInitiativePCG.Controller;
using MixedInitiativePCG.Data;
using MixedInitiativePCG.Playtest;

namespace MixedInitiativePCG.EditorTools
{
    /// <summary>
    /// Utilidad de configuración en 1 clic: genera sprites pixel-art procedurales, Tiles de Unity,
    /// DOS paletas visuales intercambiables (Pradera y Caverna Nocturna), DOS matrices de entrenamiento
    /// distintas (Clásico y Vertical) y un Grid + Tilemap listo para usar en la escena actual.
    /// </summary>
    public static class MixedInitiativeSetupUtility
    {
        private const string RootPath = "Assets/MixedInitiativePCG/SampleAssets";
        private const string SpritesPath = RootPath + "/Sprites";
        private const string TilesPath = RootPath + "/Tiles";
        private const string PalettesPath = RootPath + "/Palettes";
        private const string TrainingPath = RootPath + "/TrainingMaps";

        [MenuItem("Tools/Mixed-Initiative PCG/Crear Escena y Assets de Ejemplo (1 Clic)")]
        public static void CreateSampleSetup()
        {
            EnsureFolder("Assets/MixedInitiativePCG");
            EnsureFolder(RootPath);
            EnsureFolder(SpritesPath);
            EnsureFolder(TilesPath);
            EnsureFolder(PalettesPath);
            EnsureFolder(TrainingPath);

            // 1. Crear Paleta A: Pradera Clásica
            var paletteMeadow = CreateThemePalette(
                "Palette_Pradera",
                "Pradera Clásica",
                groundMain: new Color(0.45f, 0.29f, 0.16f),
                groundTop: new Color(0.24f, 0.72f, 0.25f),
                platformCol: new Color(0.76f, 0.54f, 0.28f),
                hazardCol: new Color(0.88f, 0.20f, 0.22f),
                coinCol: new Color(1.00f, 0.84f, 0.12f),
                blockCol: new Color(0.68f, 0.36f, 0.22f));

            // 2. Crear Paleta B: Caverna Nocturna (para demostrar cambio de recursos visuales sin tocar código)
            var paletteCavern = CreateThemePalette(
                "Palette_Caverna",
                "Caverna de Magma",
                groundMain: new Color(0.20f, 0.22f, 0.30f),
                groundTop: new Color(0.38f, 0.42f, 0.56f),
                platformCol: new Color(0.55f, 0.48f, 0.70f),
                hazardCol: new Color(1.00f, 0.42f, 0.08f),
                coinCol: new Color(0.25f, 0.95f, 0.90f),
                blockCol: new Color(0.32f, 0.30f, 0.42f));

            // 3. Crear Mapas de Entrenamiento (dos estilos distintos para demostrar cambio de matriz sin tocar código)
            var trainClassic1 = CreateTrainingAsset("Training_Clasico_01", "Plataformas Clásico 01",
@"........................
........................
.......o...o............
......=======...........
........................
...o..........o..o......
..====.......======.....
........................
......B....o......B.....
.....BB...===....BB..^..
#####BB##########BB#####
########################");

            var trainClassic2 = CreateTrainingAsset("Training_Clasico_02", "Plataformas Clásico 02",
@"........................
..............o..o......
.............======.....
....o...o...............
...=======..............
...............o........
..........=======.......
....o.............o.....
...===....B......===....
.........BB..^^.........
#######..BB..######..###
#######..BB..######..###");

            var trainVertical = CreateTrainingAsset("Training_Vertical_01", "Plataformas Vertical / Islas",
@"........................
..........o..o..........
.........======.........
...o................o...
..====............====..
..........o..o..........
.........======.........
....o..............o....
...===....B.......===...
.........BB..o..........
####....BBB.===.....####
####....BBB.........####");

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // 4. Crear o reutilizar Grid + Tilemap + MixedInitiativeLevelController en la escena
            #if UNITY_2023_1_OR_NEWER
            var existingCtrl = Object.FindFirstObjectByType<MixedInitiativeLevelController>();
#else
            var existingCtrl = Object.FindObjectOfType<MixedInitiativeLevelController>();
#endif
            MixedInitiativeLevelController controller;

            if (existingCtrl != null)
            {
                controller = existingCtrl;
            }
            else
            {
                var gridObj = new GameObject("MixedInitiative_PlatformerGrid");
                gridObj.AddComponent<Grid>();

                var tilemapObj = new GameObject("LevelTilemap");
                tilemapObj.transform.SetParent(gridObj.transform, false);
                var tilemap = tilemapObj.AddComponent<Tilemap>();
                tilemapObj.AddComponent<TilemapRenderer>();

                controller = gridObj.AddComponent<MixedInitiativeLevelController>();
                controller.targetTilemap = tilemap;
                Undo.RegisterCreatedObjectUndo(gridObj, "Crear Escena Mixed-Initiative PCG");
            }

            controller.tilePalette = paletteMeadow;
            controller.trainingMaps = new List<TrainingMapAsset> { trainClassic1, trainClassic2 };
            controller.currentMap = new MapGrid(24, 12, 0);
            controller.TrainModels();
            controller.GenerateInitialMap(AlgorithmType.WFC, 2026);
            CreateOrUpdatePlaytestSetup(controller);

            EditorUtility.SetDirty(controller);
            Selection.activeGameObject = controller.gameObject;

            // Enfocar cámara de la Scene View sobre el mapa generado
            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.in2DMode = true;
                SceneView.lastActiveSceneView.LookAt(new Vector3(12f, 6f, 0f));
                SceneView.lastActiveSceneView.size = 9f;
            }

            MixedInitiativeEditorWindow.OpenForController(controller);
            Debug.Log("[Mixed-Initiative PCG] Escena, paletas (Pradera y Caverna) y matrices de entrenamiento creadas correctamente.");
        }

        private static PlatformerTilePalette CreateThemePalette(
            string assetName,
            string displayName,
            Color groundMain,
            Color groundTop,
            Color platformCol,
            Color hazardCol,
            Color coinCol,
            Color blockCol)
        {
            string palettePath = $"{PalettesPath}/{assetName}.asset";
            var palette = AssetDatabase.LoadAssetAtPath<PlatformerTilePalette>(palettePath);
            if (palette == null)
            {
                palette = ScriptableObject.CreateInstance<PlatformerTilePalette>();
                AssetDatabase.CreateAsset(palette, palettePath);
            }

            var tGround   = CreatePixelTile($"{assetName}_Ground",   DrawGroundTex(groundMain, groundTop));
            var tPlatform = CreatePixelTile($"{assetName}_Platform", DrawPlatformTex(platformCol));
            var tHazard   = CreatePixelTile($"{assetName}_Hazard",   DrawSpikesTex(hazardCol));
            var tCoin     = CreatePixelTile($"{assetName}_Coin",     DrawCoinTex(coinCol));
            var tBlock    = CreatePixelTile($"{assetName}_Block",    DrawBrickTex(blockCol));

            palette.paletteName = displayName;
            palette.tiles = new List<TileDefinition>
            {
                new TileDefinition { id = 0, displayName = "Aire",        symbol = ".", category = TileCategory.Air,         tileAsset = null,      editorColor = new Color(0.65f, 0.85f, 1f) },
                new TileDefinition { id = 1, displayName = "Suelo",       symbol = "#", category = TileCategory.Solid,       tileAsset = tGround,   editorColor = groundTop },
                new TileDefinition { id = 2, displayName = "Plataforma",  symbol = "=", category = TileCategory.Platform,    tileAsset = tPlatform, editorColor = platformCol },
                new TileDefinition { id = 3, displayName = "Pinchos",     symbol = "^", category = TileCategory.Hazard,      tileAsset = tHazard,   editorColor = hazardCol },
                new TileDefinition { id = 4, displayName = "Moneda",      symbol = "o", category = TileCategory.Collectible, tileAsset = tCoin,     editorColor = coinCol },
                new TileDefinition { id = 5, displayName = "Bloque",      symbol = "B", category = TileCategory.Solid,       tileAsset = tBlock,    editorColor = blockCol }
            };

            palette.InvalidateCache();
            EditorUtility.SetDirty(palette);
            return palette;
        }

        private static TrainingMapAsset CreateTrainingAsset(string assetName, string title, string ascii)
        {
            string path = $"{TrainingPath}/{assetName}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<TrainingMapAsset>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<TrainingMapAsset>();
                AssetDatabase.CreateAsset(asset, path);
            }

            asset.mapTitle = title;
            asset.useExternalTextAsset = false;
            asset.asciiLayout = ascii;
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static Tile CreatePixelTile(string name, Texture2D tex)
        {
            string pngPath = $"{SpritesPath}/{name}.png";
            File.WriteAllBytes(pngPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(pngPath, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(pngPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spritePixelsPerUnit = 16;
                importer.filterMode = FilterMode.Point;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(pngPath);
            string tilePath = $"{TilesPath}/{name}.asset";
            var tile = AssetDatabase.LoadAssetAtPath<Tile>(tilePath);
            if (tile == null)
            {
                tile = ScriptableObject.CreateInstance<Tile>();
                AssetDatabase.CreateAsset(tile, tilePath);
            }
            tile.sprite = sprite;
            tile.color = Color.white;
            EditorUtility.SetDirty(tile);
            return tile;
        }

        private static Texture2D DrawGroundTex(Color body, Color top)
        {
            var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false);
            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    Color c = (y >= 12) ? top : body;
                    if (y == 11 && (x % 3 == 0)) c = top * 0.85f;
                    if (y < 11 && ((x + y * 2) % 7 == 0)) c = body * 0.82f;
                    if (x == 0 || x == 15 || y == 0 || y == 15) c *= 0.85f;
                    c.a = 1f;
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D DrawPlatformTex(Color wood)
        {
            var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false);
            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    if (y >= 9)
                    {
                        Color c = (y == 15 || y == 9) ? wood * 0.72f : wood;
                        if (x % 4 == 0) c *= 0.9f;
                        c.a = 1f;
                        tex.SetPixel(x, y, c);
                    }
                    else
                    {
                        tex.SetPixel(x, y, Color.clear);
                    }
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D DrawSpikesTex(Color spikeColor)
        {
            var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false);
            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    int localX = x % 8;
                    int distFromCenter = Mathf.Abs(localX - 3);
                    int spikeHeight = 11 - distFromCenter * 3;
                    if (y <= spikeHeight)
                    {
                        Color c = (y >= spikeHeight - 1) ? Color.Lerp(spikeColor, Color.white, 0.35f) : spikeColor;
                        c.a = 1f;
                        tex.SetPixel(x, y, c);
                    }
                    else
                    {
                        tex.SetPixel(x, y, Color.clear);
                    }
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D DrawCoinTex(Color coinColor)
        {
            var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false);
            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    float dx = (x - 7.5f) / 4.2f;
                    float dy = (y - 7.5f) / 5.2f;
                    float d = dx * dx + dy * dy;
                    if (d <= 1f)
                    {
                        Color c = (d > 0.65f) ? coinColor * 0.78f : (d < 0.25f ? Color.Lerp(coinColor, Color.white, 0.45f) : coinColor);
                        c.a = 1f;
                        tex.SetPixel(x, y, c);
                    }
                    else
                    {
                        tex.SetPixel(x, y, Color.clear);
                    }
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D DrawBrickTex(Color brick)
        {
            var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false);
            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    bool mortarH = (y == 0 || y == 8);
                    bool mortarV = ((y < 8 && (x == 0 || x == 8)) || (y >= 8 && (x == 4 || x == 12)));
                    Color c = (mortarH || mortarV) ? brick * 0.55f : brick;
                    c.a = 1f;
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            return tex;
        }


        [MenuItem("Tools/Mixed-Initiative PCG/Configurar Jugador 2D y Colisiones (Play Mode)")]
        public static void MenuSetupPlaytest()
        {
#if UNITY_2023_1_OR_NEWER
            var ctrl = Object.FindFirstObjectByType<MixedInitiativeLevelController>();
#else
            var ctrl = Object.FindObjectOfType<MixedInitiativeLevelController>();
#endif
            if (ctrl == null)
            {
                Debug.LogWarning("[Mixed-Initiative PCG] No se encontró MixedInitiativeLevelController en la escena. Ejecuta primero 'Crear Escena y Assets de Ejemplo'.");
                return;
            }
            CreateOrUpdatePlaytestSetup(ctrl);
        }

        public static void CreateOrUpdatePlaytestSetup(MixedInitiativeLevelController controller)
        {
            if (controller == null) return;

            EnsureFolder("Assets/MixedInitiativePCG");
            EnsureFolder(RootPath);
            EnsureFolder(SpritesPath);

            // 1. Adjuntar y configurar PlatformerPlaytestManager + TilemapCollider2D
            var manager = controller.GetComponent<PlatformerPlaytestManager>();
            if (manager == null)
                manager = controller.gameObject.AddComponent<PlatformerPlaytestManager>();

            manager.controller = controller;
            manager.EnsureColliderTilemaps();
            manager.SyncCollidersFromGrid(controller.currentMap);

            // 2. Crear sprite pixel-art para el personaje 2D
            Sprite playerSprite = CreateOrLoadSpriteAsset("Player2D_Hero", DrawPlayerHeroTex());

            // 3. Crear o reutilizar GameObject Player2D
            PlatformerPlayer2D player = manager.player;
            if (player == null)
            {
#if UNITY_2023_1_OR_NEWER
                player = Object.FindFirstObjectByType<PlatformerPlayer2D>();
#else
                player = Object.FindObjectOfType<PlatformerPlayer2D>();
#endif
            }

            if (player == null)
            {
                var playerGo = new GameObject("Player2D");
                var sr = playerGo.AddComponent<SpriteRenderer>();
                sr.sprite = playerSprite;
                sr.sortingOrder = 10;

                var rb = playerGo.AddComponent<Rigidbody2D>();
                rb.freezeRotation = true;
                rb.gravityScale = 3.2f;
                rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
                rb.interpolation = RigidbodyInterpolation2D.Interpolate;

                var col = playerGo.AddComponent<BoxCollider2D>();
                col.size = new Vector2(0.68f, 0.88f);
                col.offset = new Vector2(0f, -0.04f);

                player = playerGo.AddComponent<PlatformerPlayer2D>();
                player.spriteRenderer = sr;
                Undo.RegisterCreatedObjectUndo(playerGo, "Crear Player2D");
            }
            else
            {
                var sr = player.GetComponent<SpriteRenderer>();
                if (sr != null && sr.sprite == null) sr.sprite = playerSprite;
            }

            player.playtestManager = manager;
            manager.player = player;
            manager.RepositionPlayerToSpawn();
            EditorUtility.SetDirty(player);
            EditorUtility.SetDirty(manager);

            // 4. Configurar Main Camera para seguimiento 2D en Play Mode
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                mainCam.orthographic = true;
                mainCam.backgroundColor = new Color(0.14f, 0.22f, 0.34f);
                var camFollow = mainCam.GetComponent<PlatformerCameraFollow2D>();
                if (camFollow == null)
                    camFollow = mainCam.gameObject.AddComponent<PlatformerCameraFollow2D>();
                camFollow.controller = controller;
                camFollow.target = player.transform;
                camFollow.SnapToTarget();
                EditorUtility.SetDirty(camFollow);
            }
        }

        private static Sprite CreateOrLoadSpriteAsset(string name, Texture2D tex)
        {
            string pngPath = $"{SpritesPath}/{name}.png";
            File.WriteAllBytes(pngPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(pngPath, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(pngPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spritePixelsPerUnit = 16;
                importer.filterMode = FilterMode.Point;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(pngPath);
        }

        private static Texture2D DrawPlayerHeroTex()
        {
            var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false);
            Color skin   = new Color(1.00f, 0.82f, 0.65f);
            Color tunic  = new Color(0.18f, 0.56f, 0.96f);
            Color cap    = new Color(0.92f, 0.24f, 0.24f);
            Color boots  = new Color(0.24f, 0.16f, 0.12f);
            Color eye    = new Color(0.10f, 0.10f, 0.14f);

            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    Color c = Color.clear;

                    // Botas
                    if (y <= 2 && ((x >= 4 && x <= 6) || (x >= 9 && x <= 11)))
                        c = boots;
                    // Cuerpo / túnica
                    else if (y >= 3 && y <= 8 && x >= 4 && x <= 11)
                        c = tunic;
                    // Cabeza
                    else if (y >= 9 && y <= 13 && x >= 4 && x <= 11)
                        c = skin;
                    // Gorra
                    else if (y >= 13 && y <= 15 && x >= 3 && x <= 12)
                        c = cap;

                    // Ojo mirando a la derecha
                    if ((y == 11 || y == 12) && x == 10)
                        c = eye;

                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            return tex;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace("\\", "/");
            string name = Path.GetFileName(path);
            AssetDatabase.CreateFolder(parent, name);
        }
    }
}
