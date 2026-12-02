using System;
using UnityEditor;
using UnityEngine;

namespace UnscriptedEngine.Editor.Scaffolding
{
    internal static class PrefabComponentReplacement
    {
        public static void Replace(GameObject root, Type baseType, Type generatedType)
        {
            var original = root.GetComponent(baseType);
            var replacement = root.AddComponent(generatedType);
            // Copy inherited serialized fields, including references already remapped into this clone.
            EditorUtility.CopySerializedManagedFieldsOnly(original, replacement);
            if (original is Behaviour oldBehaviour && replacement is Behaviour newBehaviour)
                newBehaviour.enabled = oldBehaviour.enabled;

            // Components anywhere in the hierarchy may reference the original controller/pawn.
            foreach (var component in root.GetComponentsInChildren<Component>(true))
            {
                if (component == null || component == original) continue;
                var serialized = new SerializedObject(component);
                var property = serialized.GetIterator();
                while (property.Next(true))
                    if (property.propertyType == SerializedPropertyType.ObjectReference
                        && property.objectReferenceValue == original)
                        property.objectReferenceValue = replacement;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            UnityEngine.Object.DestroyImmediate(original);
        }
    }
}
