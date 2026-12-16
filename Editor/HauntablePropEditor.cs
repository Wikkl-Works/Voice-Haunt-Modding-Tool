using UnityEditor;

namespace VoiceHunt.Modding.EditorTools
{
    /// <summary>Hauntable Prop inspector: the Timing slider only shows when Automatic Timing is off.</summary>
    [CustomEditor(typeof(HauntableProp))]
    [CanEditMultipleObjects]
    public class HauntablePropEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            var automaticTiming = serializedObject.FindProperty(nameof(HauntableProp.automaticTiming));
            var excluded = automaticTiming.boolValue && !automaticTiming.hasMultipleDifferentValues
                ? new[] { "m_Script", nameof(HauntableProp.timing) }
                : new[] { "m_Script" };
            DrawPropertiesExcluding(serializedObject, excluded);

            serializedObject.ApplyModifiedProperties();
        }
    }
}
