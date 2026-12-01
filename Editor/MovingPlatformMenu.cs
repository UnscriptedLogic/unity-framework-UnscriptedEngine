using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnscriptedEngine.Gameplay;

namespace UnscriptedEngine.Editor
{
    public static class MovingPlatformMenu
    {
        private const string MenuPath = "Tools/UnscriptedEngine/Gameplay/Create Moving Platform";

        [MenuItem(MenuPath)]
        private static void CreateInCurrentStage()
        {
            Vector3 origin = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
            Selection.activeGameObject = Create(origin).gameObject;
        }

        [MenuItem(MenuPath, true)]
        private static bool CanCreate() => !EditorApplication.isPlayingOrWillChangePlaymode;

        public static ObjectTranslaterComponent Create(Vector3 position)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Create moving platform");
            GameObject root = new("Moving Platform");
            StageUtility.PlaceGameObjectInCurrentStage(root);
            root.transform.position = position;
            Undo.RegisterCreatedObjectUndo(root, "Create moving platform");

            Vector3 deckSize = new(3f, .3f, 3f);
            Rigidbody body = Undo.AddComponent<Rigidbody>(root);
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;

            GameObject deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Undo.RegisterCreatedObjectUndo(deck, "Create platform deck");
            deck.name = "Deck";
            Undo.SetTransformParent(deck.transform, root.transform, "Attach deck");
            deck.transform.localPosition = Vector3.zero;
            deck.transform.localScale = deckSize;

            GameObject riderZone = new("Rider Attachment");
            Undo.RegisterCreatedObjectUndo(riderZone, "Create rider attachment");
            Undo.SetTransformParent(riderZone.transform, root.transform, "Attach rider zone");
            riderZone.transform.localPosition = Vector3.up * .55f;
            BoxCollider trigger = Undo.AddComponent<BoxCollider>(riderZone);
            trigger.isTrigger = true;
            trigger.size = new Vector3(deckSize.x, 1f, deckSize.z);
            Undo.AddComponent<MovementAttachmentZone>(riderZone);

            ObjectTranslaterComponent motion = Undo.AddComponent<ObjectTranslaterComponent>(root);
            motion.PlayOnAwake = true;
            motion.MotionMode = ObjectMotionMode.PhysicsKinematic;
            motion.Completion = ObjectMotionCompletion.PingPong;
            motion.Speed = 2f;
            motion.Points = new[] { Vector3.right * 6f };
            Undo.CollapseUndoOperations(group);
            return motion;
        }
    }
}
