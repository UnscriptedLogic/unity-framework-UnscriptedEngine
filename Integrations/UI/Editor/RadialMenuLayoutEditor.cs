using UnityEditor;

namespace UnscriptedEngine.UI.Editor
{
    [CustomEditor(typeof(RadialMenuLayout))]
    [CanEditMultipleObjects]
    internal sealed class RadialMenuLayoutEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject, "m_Padding", "m_ChildAlignment");
            serializedObject.ApplyModifiedProperties();
        }
    }
}
