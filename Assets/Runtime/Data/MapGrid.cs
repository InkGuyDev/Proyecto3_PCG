using System;
using System.Collections.Generic;
using UnityEngine;

namespace MixedInitiativePCG.Data
{
    /// <summary>
    /// Representación compartida de mapa 2D utilizada por WFC, Cadenas de Markov,
    /// las heurísticas de evaluación y las herramientas de edición manual.
    /// Convención de coordenadas: x in [0, width-1] (izq->der), y in [0, height-1] (abajo->arriba),
    /// coincidiendo directamente con Unity Tilemap (Vector3Int(x, y, 0)).
    /// </summary>
    [Serializable]
    public class MapGrid
    {
        [SerializeField] private int width = 24;
        [SerializeField] private int height = 12;
        [SerializeField] private int[] cells;
        [SerializeField] private bool[] protectedMask;
        [SerializeField] private bool[] selectedMask;

        public int Width => width;
        public int Height => height;
        public int CellCount => width * height;

        public MapGrid(int width, int height, int defaultTileId = 0)
        {
            this.width = Mathf.Max(1, width);
            this.height = Mathf.Max(1, height);
            int total = this.width * this.height;
            cells = new int[total];
            protectedMask = new bool[total];
            selectedMask = new bool[total];

            for (int i = 0; i < total; i++)
                cells[i] = defaultTileId;
        }

        public void EnsureValidArrays(int defaultTileId = 0)
        {
            width = Mathf.Max(1, width);
            height = Mathf.Max(1, height);
            int total = width * height;

            if (cells == null || cells.Length != total)
            {
                cells = new int[total];
                for (int i = 0; i < total; i++) cells[i] = defaultTileId;
            }
            if (protectedMask == null || protectedMask.Length != total)
                protectedMask = new bool[total];
            if (selectedMask == null || selectedMask.Length != total)
                selectedMask = new bool[total];
        }

        public bool InBounds(int x, int y)
        {
            return x >= 0 && x < width && y >= 0 && y < height;
        }

        public int ToIndex(int x, int y) => y * width + x;

        public Vector2Int ToCoords(int index) => new Vector2Int(index % width, index / width);

        public int GetCell(int x, int y)
        {
            EnsureValidArrays();
            if (!InBounds(x, y)) return -1;
            return cells[y * width + x];
        }

        public void SetCell(int x, int y, int tileId)
        {
            EnsureValidArrays();
            if (!InBounds(x, y)) return;
            cells[y * width + x] = tileId;
        }

        public bool IsProtected(int x, int y)
        {
            EnsureValidArrays();
            if (!InBounds(x, y)) return false;
            return protectedMask[y * width + x];
        }

        public void SetProtected(int x, int y, bool value)
        {
            EnsureValidArrays();
            if (!InBounds(x, y)) return;
            protectedMask[y * width + x] = value;
        }

        public bool IsSelected(int x, int y)
        {
            EnsureValidArrays();
            if (!InBounds(x, y)) return false;
            return selectedMask[y * width + x];
        }

        public void SetSelected(int x, int y, bool value)
        {
            EnsureValidArrays();
            if (!InBounds(x, y)) return;
            selectedMask[y * width + x] = value;
        }

        public void ClearSelection()
        {
            EnsureValidArrays();
            Array.Clear(selectedMask, 0, selectedMask.Length);
        }

        public void ClearProtections()
        {
            EnsureValidArrays();
            Array.Clear(protectedMask, 0, protectedMask.Length);
        }

        public void SelectAll()
        {
            EnsureValidArrays();
            for (int i = 0; i < selectedMask.Length; i++)
                selectedMask[i] = true;
        }

        public void ProtectSelectedRegion(bool protectValue)
        {
            EnsureValidArrays();
            for (int i = 0; i < selectedMask.Length; i++)
            {
                if (selectedMask[i])
                    protectedMask[i] = protectValue;
            }
        }

        public int CountSelectedCells()
        {
            EnsureValidArrays();
            int count = 0;
            for (int i = 0; i < selectedMask.Length; i++)
                if (selectedMask[i]) count++;
            return count;
        }

        public int CountProtectedCells()
        {
            EnsureValidArrays();
            int count = 0;
            for (int i = 0; i < protectedMask.Length; i++)
                if (protectedMask[i]) count++;
            return count;
        }

        public int CountModifiableCells(bool partialRegionOnly)
        {
            EnsureValidArrays();
            int count = 0;
            for (int i = 0; i < cells.Length; i++)
            {
                if (protectedMask[i]) continue;
                if (partialRegionOnly && !selectedMask[i]) continue;
                count++;
            }
            return count;
        }

        public bool IsModifiable(int x, int y, bool partialRegionOnly)
        {
            if (!InBounds(x, y)) return false;
            int idx = y * width + x;
            if (protectedMask[idx]) return false;
            if (partialRegionOnly && !selectedMask[idx]) return false;
            return true;
        }

        public MapGrid Clone()
        {
            EnsureValidArrays();
            var copy = new MapGrid(width, height);
            Array.Copy(cells, copy.cells, cells.Length);
            Array.Copy(protectedMask, copy.protectedMask, protectedMask.Length);
            Array.Copy(selectedMask, copy.selectedMask, selectedMask.Length);
            return copy;
        }

        public void Resize(int newWidth, int newHeight, int defaultTileId = 0)
        {
            EnsureValidArrays(defaultTileId);
            newWidth = Mathf.Max(4, newWidth);
            newHeight = Mathf.Max(4, newHeight);

            var newCells = new int[newWidth * newHeight];
            var newProt = new bool[newWidth * newHeight];
            var newSel = new bool[newWidth * newHeight];

            for (int i = 0; i < newCells.Length; i++)
                newCells[i] = defaultTileId;

            int copyW = Mathf.Min(width, newWidth);
            int copyH = Mathf.Min(height, newHeight);

            for (int y = 0; y < copyH; y++)
            {
                for (int x = 0; x < copyW; x++)
                {
                    int oldIdx = y * width + x;
                    int newIdx = y * newWidth + x;
                    newCells[newIdx] = cells[oldIdx];
                    newProt[newIdx] = protectedMask[oldIdx];
                    newSel[newIdx] = selectedMask[oldIdx];
                }
            }

            width = newWidth;
            height = newHeight;
            cells = newCells;
            protectedMask = newProt;
            selectedMask = newSel;
        }

        /// <summary>
        /// Verifica estrictamente que ninguna celda protegida o fuera de la región autorizada fue alterada.
        /// </summary>
        public bool VerifyPreservationAgainst(MapGrid original, bool partialRegionOnly, out Vector2Int violatedCell)
        {
            violatedCell = new Vector2Int(-1, -1);
            if (original == null || original.width != width || original.height != height)
                return false;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    bool mustPreserve = original.IsProtected(x, y) || (partialRegionOnly && !original.IsSelected(x, y));
                    if (mustPreserve && GetCell(x, y) != original.GetCell(x, y))
                    {
                        violatedCell = new Vector2Int(x, y);
                        return false;
                    }
                }
            }
            return true;
        }

        public List<Vector2Int> GetDifferentCells(MapGrid other)
        {
            var diffs = new List<Vector2Int>();
            if (other == null || other.width != width || other.height != height)
                return diffs;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (GetCell(x, y) != other.GetCell(x, y))
                        diffs.Add(new Vector2Int(x, y));
                }
            }
            return diffs;
        }
    }
}
