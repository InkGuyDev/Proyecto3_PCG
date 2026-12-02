using UnityEditor;
using UnityEngine;
using MixedInitiativePCG.Controller;

namespace MixedInitiativePCG.EditorTools
{
    /// <summary>
    /// Inspector personalizado para MixedInitiativeLevelController que da acceso directo
    /// a la ventana de co-creación y acciones rápidas sin depender del Inspector genérico.
    /// </summary>
    [CustomEditor(typeof(MixedInitiativeLevelController))]
    public class MixedInitiativeSceneEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            var ctrl = (MixedInitiativeLevelController)target;

            EditorGUILayout.Space(4);
            Color prev = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.35f, 0.85f, 1f);
            if (GUILayout.Button("Abrir Ventana de Iniciativa Mixta (Level Designer)", GUILayout.Height(36)))
            {
                MixedInitiativeEditorWindow.OpenForController(ctrl);
            }
            GUI.backgroundColor = prev;

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Entrenar Modelos", GUILayout.Height(26)))
            {
                ctrl.TrainModels();
                SceneView.RepaintAll();
            }
            if (GUILayout.Button("Refrescar Tilemap", GUILayout.Height(26)))
            {
                ctrl.RenderToTilemap();
                SceneView.RepaintAll();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(8);
            DrawDefaultInspector();
        }
    }
}
