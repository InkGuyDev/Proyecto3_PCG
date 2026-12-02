using UnityEditor;
using UnityEngine;
using MixedInitiativePCG.Data;

namespace MixedInitiativePCG.EditorTools
{
    /// <summary>
    /// Inspector personalizado para TrainingMapAsset que facilita importar archivos .txt/.csv externos
    /// y validar el formato de la matriz de entrenamiento.
    /// </summary>
    [CustomEditor(typeof(TrainingMapAsset))]
    public class TrainingMapAssetEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            var asset = (TrainingMapAsset)target;
            DrawDefaultInspector();

            EditorGUILayout.Space(8);
            if (asset.externalTextAsset != null)
            {
                if (GUILayout.Button("Copiar contenido del TextAsset al campo ASCII"))
                {
                    Undo.RecordObject(asset, "Importar TextAsset");
                    asset.asciiLayout = asset.externalTextAsset.text;
                    EditorUtility.SetDirty(asset);
                }
            }

            string raw = asset.GetRawText();
            if (!string.IsNullOrWhiteSpace(raw))
            {
                var lines = raw.Split(new[] { "\r\n", "\n", "\r" }, System.StringSplitOptions.RemoveEmptyEntries);
                int h = lines.Length;
                int w = h > 0 ? lines[0].Trim().Length : 0;
                EditorGUILayout.HelpBox($"Vista rápida: {h} filas detectadas (primera fila: {w} caracteres).", MessageType.Info);
            }
        }
    }
}
