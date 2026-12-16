using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace VoiceHunt.Modding.EditorTools
{
    /// <summary>Voice Haunt → Spectator Bounds: generates the map's <see cref="SpectatorBounds"/> from its colliders.</summary>
    public class SpectatorBoundsWindow : EditorWindow
    {
        [SerializeField] private SpectatorBoundsGenerator.Settings settings = new();
        private SerializedObject serializedWindow;
        private string result;

        [MenuItem("Voice Haunt/Spectator Bounds", priority = 20)]
        public static void Open()
        {
            var window = GetWindow<SpectatorBoundsWindow>("Spectator Bounds");
            window.minSize = new Vector2(320f, 260f);
        }

        private void OnEnable() => serializedWindow = new SerializedObject(this);

        private void OnGUI()
        {
            var scene = SceneManager.GetActiveScene();

            EditorGUILayout.HelpBox(
                "Spectators fly inside the Spectator Bounds boxes together. Generate makes boxes around the played part of the " +
                $"active scene, under the '{SpectatorBoundsGenerator.RootName}' object (replacing the boxes there). You can also " +
                "add boxes yourself: Add Component → Voice Haunt → Spectator Bounds, then move, rotate and scale them.", MessageType.Info);

            serializedWindow.Update();
            var property = serializedWindow.FindProperty(nameof(settings));
            property.isExpanded = true;
            foreach (var child in ChildrenOf(property))
                EditorGUILayout.PropertyField(child, true);
            serializedWindow.ApplyModifiedProperties();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Scene", string.IsNullOrEmpty(scene.name) ? "(untitled)" : scene.name);
            EditorGUILayout.LabelField("Boxes", SpectatorBoundsGenerator.Find(scene).Count.ToString());

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Generate", GUILayout.Height(28f)))
                {
                    var count = SpectatorBoundsGenerator.Generate(scene, settings);
                    result = count < 0 ? settings.follow == SpectatorBoundsGenerator.Follow.Props ? "The scene has no props or spawn positions to generate from." : "The scene has no colliders on the ground layers to generate from." : $"Made {count} boxes.";
                    if (count >= 0)
                        SpectatorBoundsGenerator.SelectRoot(scene);
                }

                if (GUILayout.Button("Select", GUILayout.Height(28f), GUILayout.Width(80f)))
                    SpectatorBoundsGenerator.SelectRoot(scene);
            }

            if (!string.IsNullOrEmpty(result))
                EditorGUILayout.HelpBox(result, MessageType.None);
        }

        private static System.Collections.Generic.IEnumerable<SerializedProperty> ChildrenOf(SerializedProperty property)
        {
            var iterator = property.Copy();
            var end = property.GetEndProperty();
            if (!iterator.NextVisible(true))
                yield break;
            while (!SerializedProperty.EqualContents(iterator, end))
            {
                yield return iterator.Copy();
                if (!iterator.NextVisible(false))
                    yield break;
            }
        }
    }
}
