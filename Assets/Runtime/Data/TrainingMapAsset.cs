using System;
using System.Collections.Generic;
using UnityEngine;

namespace MixedInitiativePCG.Data
{
    /// <summary>
    /// Almacena un ejemplo de entrenamiento en formato ASCII o CSV.
    /// Permite cargar diferentes matrices de entrenamiento sin modificar el código fuente.
    /// La primera línea del texto corresponde a la fila superior (y = Height - 1) del Tilemap.
    /// </summary>
    [CreateAssetMenu(fileName = "NewTrainingMap", menuName = "Mixed-Initiative PCG/Training Map Asset")]
    public class TrainingMapAsset : ScriptableObject
    {
        public string mapTitle = "Ejemplo de Entrenamiento";

        [Tooltip("Opcional: archivo .txt o .csv externo. Si se activa 'useExternalTextAsset', se leerá directamente de aquí.")]
        public TextAsset externalTextAsset;
        public bool useExternalTextAsset = false;

        [TextArea(10, 24)]
        [Tooltip("Matriz de entrenamiento. Cada carácter corresponde al símbolo de PlatformerTilePalette (también acepta valores separados por comas).")]
        public string asciiLayout =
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
########################";

        public string GetRawText()
        {
            if (useExternalTextAsset && externalTextAsset != null)
                return externalTextAsset.text;
            return asciiLayout;
        }

        public bool TryParse(PlatformerTilePalette palette, out MapGrid parsedGrid, out string errorMessage)
        {
            parsedGrid = null;
            errorMessage = string.Empty;

            if (palette == null)
            {
                errorMessage = "No se asignó una PlatformerTilePalette.";
                return false;
            }

            string raw = GetRawText();
            if (string.IsNullOrWhiteSpace(raw))
            {
                errorMessage = $"El asset '{name}' está vacío.";
                return false;
            }

            var rawLines = raw.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries);
            var cleanLines = new List<string>();
            foreach (var line in rawLines)
            {
                string trimmed = line.Trim();
                if (!string.IsNullOrEmpty(trimmed) && !trimmed.StartsWith("//"))
                    cleanLines.Add(trimmed);
            }

            if (cleanLines.Count == 0)
            {
                errorMessage = $"El asset '{name}' no contiene filas válidas.";
                return false;
            }

            bool isCsv = cleanLines[0].Contains(",");
            int height = cleanLines.Count;
            int width = 0;

            var parsedRows = new List<List<int>>();
            int fallbackAirId = palette.GetDefaultAirId();

            for (int row = 0; row < height; row++)
            {
                var rowIds = new List<int>();
                if (isCsv)
                {
                    string[] tokens = cleanLines[row].Split(',');
                    foreach (string rawTok in tokens)
                    {
                        string tok = rawTok.Trim();
                        if (string.IsNullOrEmpty(tok)) continue;

                        if (int.TryParse(tok, out int numericId) && palette.GetById(numericId) != null)
                        {
                            rowIds.Add(numericId);
                        }
                        else
                        {
                            var def = palette.GetBySymbol(tok[0]);
                            rowIds.Add(def != null ? def.id : fallbackAirId);
                        }
                    }
                }
                else
                {
                    foreach (char c in cleanLines[row])
                    {
                        if (char.IsWhiteSpace(c)) continue;
                        var def = palette.GetBySymbol(c);
                        if (def == null)
                        {
                            Debug.LogWarning($"[TrainingMapAsset:{name}] Símbolo desconocido '{c}' en fila {row}. Se reemplazó por Air ({fallbackAirId}).");
                            rowIds.Add(fallbackAirId);
                        }
                        else
                        {
                            rowIds.Add(def.id);
                        }
                    }
                }

                if (row == 0)
                    width = rowIds.Count;
                else if (rowIds.Count != width)
                {
                    // Normalizamos filas con longitud distinta rellenando o recortando con aviso
                    while (rowIds.Count < width) rowIds.Add(fallbackAirId);
                    if (rowIds.Count > width) rowIds.RemoveRange(width, rowIds.Count - width);
                }

                parsedRows.Add(rowIds);
            }

            if (width <= 0 || height <= 0)
            {
                errorMessage = $"Dimensiones inválidas ({width}x{height}) en '{name}'.";
                return false;
            }

            parsedGrid = new MapGrid(width, height, fallbackAirId);
            // Fila 0 del texto = parte superior (y = height - 1) para corresponder visualmente al Tilemap
            for (int row = 0; row < height; row++)
            {
                int y = height - 1 - row;
                for (int x = 0; x < width; x++)
                {
                    parsedGrid.SetCell(x, y, parsedRows[row][x]);
                }
            }

            return true;
        }
    }
}
