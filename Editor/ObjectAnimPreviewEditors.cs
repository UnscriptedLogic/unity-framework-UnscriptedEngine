using UnityEditor;
using UnityEngine;

namespace UnscriptedEngine.Editor
{
    internal abstract class ObjectAnimPreviewEditor : UnityEditor.Editor
    {
        protected abstract string PreviewLabel { get; }

        public override void OnInspectorGUI()
        {
            using (new EditorGUI.DisabledScope(ObjectAnimPreview.IsActive)) DrawDefaultInspector();

            Behaviour animation = target as Behaviour;
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(targets.Length != 1 || !ObjectAnimPreview.CanStart(animation)))
                    if (GUILayout.Button(PreviewLabel)) ObjectAnimPreview.Start(animation, Repaint);

                if (ObjectAnimPreview.IsPreviewing(animation) && GUILayout.Button("Stop Preview"))
                    ObjectAnimPreview.Stop();
            }
        }

        protected void OnDisable()
        {
            if (ObjectAnimPreview.IsPreviewing(target as Behaviour)) ObjectAnimPreview.Stop();
        }
    }

    [CanEditMultipleObjects]
    [CustomEditor(typeof(ObjectAnimBrain))]
    internal sealed class ObjectAnimBrainEditor : ObjectAnimPreviewEditor
    {
        protected override string PreviewLabel => "Preview All";
    }

    [CanEditMultipleObjects]
    [CustomEditor(typeof(ObjectAnimComponent), true)]
    internal sealed class ObjectAnimComponentEditor : ObjectAnimPreviewEditor
    {
        protected override string PreviewLabel => "Preview";
    }
}
