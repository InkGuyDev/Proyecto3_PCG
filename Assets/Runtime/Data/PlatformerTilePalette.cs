using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace MixedInitiativePCG.Data
{
    [Serializable]
    public class TileDefinition
    {
        public int id;
        public string displayName = "Tile";
        [Tooltip("Carácter único usado en matrices de entrenamiento ASCII/CSV (ej. '.', '#', '=', '^', 'o', 'B').")]
        public string symbol = ".";
        public TileCategory category = TileCategory.Air;
        [Tooltip("Recurso visual de Unity Tilemap (Tile, RuleTile, AnimatedTile). Dejar vacío para Aire/Espacio abierto.")]
        public TileBase tileAsset;
        public Color editorColor = Color.white;

        public char SymbolChar => string.IsNullOrEmpty(symbol) ? '.' : symbol[0];
    }

    /// <summary>
    /// ScriptableObject que desacopla la representación lógica (IDs) de los recursos visuales (TileBase).
    /// Permite intercambiar completamente el aspecto visual sin modificar código fuente.
    /// </summary>
    [CreateAssetMenu(fileName = "NewPlatformerTilePalette", menuName = "Mixed-Initiative PCG/Tile Palette (2D Platformer)")]
    public class PlatformerTilePalette : ScriptableObject
    {
        public string paletteName = "Paleta Plataformas 2D";
        public List<TileDefinition> tiles = new List<TileDefinition>();

        private Dictionary<int, TileDefinition> _byId;
        private Dictionary<char, TileDefinition> _bySymbol;

        private void RebuildLookup()
        {
            _byId = new Dictionary<int, TileDefinition>();
            _bySymbol = new Dictionary<char, TileDefinition>();

            if (tiles == null) return;
            foreach (var t in tiles)
            {
                if (t == null) continue;
                _byId[t.id] = t;
                _bySymbol[t.SymbolChar] = t;
            }
        }

        public void InvalidateCache()
        {
            _byId = null;
            _bySymbol = null;
        }

        private void OnValidate()
        {
            InvalidateCache();
        }

        public TileDefinition GetById(int id)
        {
            if (_byId == null) RebuildLookup();
            _byId.TryGetValue(id, out var def);
            return def;
        }

        public TileDefinition GetBySymbol(char symbol)
        {
            if (_bySymbol == null) RebuildLookup();
            _bySymbol.TryGetValue(symbol, out var def);
            return def;
        }

        public TileCategory GetCategory(int id)
        {
            var def = GetById(id);
            return def != null ? def.category : TileCategory.Air;
        }

        public TileBase GetTileAsset(int id)
        {
            var def = GetById(id);
            return def != null ? def.tileAsset : null;
        }

        public Color GetEditorColor(int id)
        {
            var def = GetById(id);
            return def != null ? def.editorColor : Color.magenta;
        }

        public int GetDefaultAirId()
        {
            if (tiles != null)
            {
                foreach (var t in tiles)
                {
                    if (t != null && t.category == TileCategory.Air)
                        return t.id;
                }
                if (tiles.Count > 0 && tiles[0] != null)
                    return tiles[0].id;
            }
            return 0;
        }

        public List<int> GetAllIds()
        {
            var ids = new List<int>();
            if (tiles == null) return ids;
            foreach (var t in tiles)
            {
                if (t != null && !ids.Contains(t.id))
                    ids.Add(t.id);
            }
            return ids;
        }
    }
}
