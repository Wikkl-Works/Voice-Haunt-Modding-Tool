using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace VoiceHunt.Modding.EditorTools
{
    /// <summary>Resize handles for <see cref="SpectatorBounds"/> in the Scene view.</summary>
    [CustomEditor(typeof(SpectatorBounds))]
    public class SpectatorBoundsEditor : Editor
    {
        private readonly BoxBoundsHandle handle = new();

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space();
            if (GUILayout.Button("Open Generator"))
                SpectatorBoundsWindow.Open();
        }

        private void OnSceneGUI()
        {
            var bounds = (SpectatorBounds)target;
            using (new Handles.DrawingScope(new Color(0.45f, 0.8f, 1f), bounds.transform.localToWorldMatrix))
            {
                handle.center = bounds.center;
                handle.size = bounds.size;

                EditorGUI.BeginChangeCheck();
                handle.DrawHandle();
                if (!EditorGUI.EndChangeCheck())
                    return;

                Undo.RecordObject(bounds, "Resize Spectator Bounds");
                bounds.center = handle.center;
                bounds.size = handle.size;
            }
        }
    }
}
