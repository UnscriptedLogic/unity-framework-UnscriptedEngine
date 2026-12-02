using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UnscriptedEngine.Editor.Scaffolding
{
    public sealed class MountScaffoldWindow : EditorWindow
    {
        private enum CreationMode { LinkedPrefab, UnpackedCopy, NewCSharpClass }

        [Serializable]
        private sealed class PendingMount
        {
            public string prefabGuid;
            public string scriptPath;
            public string className;
            public string prefabFolderGuid;
            public string mountName;
            public string sceneHandleData;
            public int sceneHandle; // Read requests queued by older versions.
            public Vector3 position;
        }

        private const string PendingKey = "UnscriptedEngine.MountScaffold.Pending";
        public static Func<GameObject> DefaultPrefab { get; set; }

        [SerializeField] private GameObject prefab;
        [SerializeField] private CreationMode mode;
        [SerializeField] private string mountName = "MyMount";
        [SerializeField] private bool placeInScene;
        [SerializeField] private DefaultAsset outputFolder;
        [SerializeField] private string error;

        [MenuItem("Tools/UnscriptedEngine/Gameplay/Create Mount...")]
        private static void Open()
        {
            var window = GetWindow<MountScaffoldWindow>("Create Mount");
            if (window.prefab == null) window.prefab = DefaultPrefab?.Invoke();
        }

        private void OnEnable()
        {
            minSize = new Vector2(440, 300);
            if (outputFolder == null) outputFolder = AssetDatabase.LoadAssetAtPath<DefaultAsset>("Assets");
        }

        private void OnGUI()
        {
            mountName = EditorGUILayout.TextField("Name", mountName);
            prefab = (GameObject)EditorGUILayout.ObjectField("Mount Prefab", prefab, typeof(GameObject), false);
            mode = (CreationMode)EditorGUILayout.EnumPopup("Creation Mode", mode);
            placeInScene = EditorGUILayout.Toggle("Place in Scene", placeInScene);
            if (!placeInScene || mode == CreationMode.NewCSharpClass)
                outputFolder = ScaffoldFolderField.Draw("Output Folder", outputFolder);

            string folder = AssetDatabase.GetAssetPath(outputFolder);
            string output = placeInScene ? $"Scene object: {mountName.Trim()}" : "";
            if (!placeInScene || mode == CreationMode.NewCSharpClass)
                output = PrefabPath(folder + "/Prefabs", mountName.Trim()) + (placeInScene ? "\n" + output : "");
            if (mode == CreationMode.NewCSharpClass)
                output += "\n" + ScriptPath(folder, "P_" + mountName.Trim());
            EditorGUILayout.HelpBox(output, MessageType.None);

            if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Error);
            bool pending = !string.IsNullOrEmpty(SessionState.GetString(PendingKey, ""));
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode
                || EditorApplication.isCompiling || EditorApplication.isUpdating))
            {
                if (pending)
                {
                    EditorGUILayout.HelpBox("Generation pending. Fix any Console errors, then retry. Cancel keeps the generated script.", MessageType.Info);
                    if (GUILayout.Button("Finish Pending Mount")) Run(Finish);
                    if (GUILayout.Button("Cancel Pending Generation"))
                    {
                        SessionState.EraseString(PendingKey);
                        error = null;
                    }
                }
                else if (GUILayout.Button("Create Mount")) Run(Create);
            }
        }

        private void Run(Action operation)
        {
            error = null;
            try { operation(); }
            catch (Exception exception) { error = exception.Message; }
        }

        private static string PrefabPath(string folder, string name) => $"{folder}/{name}.prefab";
        private static string ScriptPath(string folder, string typeName) => $"{folder}/Scripts/{typeName}.cs";

        private static void RequireUnusedPath(string path)
        {
            if (!string.IsNullOrEmpty(path) && (File.Exists(path) || File.Exists(path + ".meta") || Directory.Exists(path)))
                throw new IOException($"An output already exists at {path}. Choose another name or output folder.");
        }

        private static string SceneHandleData(Scene scene)
        {
#if UNITY_6000_4_OR_NEWER
            return scene.handle.GetRawData().ToString();
#else
            return scene.handle.ToString();
#endif
        }

        private void Create()
        {
            var pawnType = ValidatePrefab(prefab);
            string name = mountName.Trim();
            if (!Regex.IsMatch(name, @"\A[A-Za-z][A-Za-z0-9_]*\z"))
                throw new InvalidOperationException("Name must start with a letter and contain only letters, digits, and underscores.");
            if (Regex.IsMatch(name, @"\A(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])\z", RegexOptions.IgnoreCase))
                throw new InvalidOperationException("Choose a name that can be used as a filename.");

            bool generateClass = mode == CreationMode.NewCSharpClass;
            string folder = AssetDatabase.GetAssetPath(outputFolder);
            if ((!placeInScene || generateClass) && (!IsAssetsFolder(folder)
                || folder.Split('/').Any(part => part.Equals("Editor", StringComparison.OrdinalIgnoreCase)
                    || part.Equals("Resources", StringComparison.OrdinalIgnoreCase))))
                throw new InvalidOperationException("Choose a runtime output folder under Assets, outside Editor and Resources.");

            var scene = SceneManager.GetActiveScene();
            var position = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
            if (placeInScene && (!scene.IsValid() || !scene.isLoaded))
                throw new InvalidOperationException("Open a scene first.");

            string prefabFolder = !placeInScene || generateClass ? folder + "/Prefabs" : "";
            if (!string.IsNullOrEmpty(prefabFolder)) RequireUnusedPath(PrefabPath(prefabFolder, name));
            if (!generateClass)
            {
                if (!placeInScene) ScaffoldPlan.EnsureFolder(prefabFolder);
                CreateMount(prefab, scene, position, mode == CreationMode.LinkedPrefab, prefabFolder, name);
                return;
            }

            string typeName = "P_" + name;
            if (pawnType.IsSealed || !pawnType.IsVisible || pawnType.IsGenericType)
                throw new InvalidOperationException("The source pawn must be a public, inheritable class.");
            if (AppDomain.CurrentDomain.GetAssemblies().Any(assembly => assembly.GetType(typeName) != null)
                || AssetDatabase.FindAssets(typeName + " t:MonoScript").Any(guid =>
                    Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(guid)) == typeName))
                throw new InvalidOperationException("A script with that class name already exists.");

            string path = ScriptPath(folder, typeName);
            RequireUnusedPath(path);
            ScaffoldPlan.EnsureFolder(prefabFolder);
            ScaffoldPlan.EnsureFolder(folder + "/Scripts");
            using (var stream = new FileStream(path, FileMode.CreateNew))
            using (var writer = new StreamWriter(stream))
                writer.WriteLine($"public class {typeName} : global::{pawnType.FullName.Replace('+', '.')}\n{{\n}}");

            var pending = new PendingMount
            {
                prefabGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(prefab)),
                scriptPath = path,
                className = typeName,
                mountName = name,
                prefabFolderGuid = AssetDatabase.AssetPathToGUID(prefabFolder),
                sceneHandleData = placeInScene ? SceneHandleData(scene) : "",
                position = position
            };
            SessionState.SetString(PendingKey, JsonUtility.ToJson(pending));
            AssetDatabase.Refresh();
        }


        [InitializeOnLoadMethod]
        private static void ResumeAfterReload()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(PendingKey, "")))
                EditorApplication.update += ResumeWhenReady;
        }

        private static void ResumeWhenReady()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating
                || EditorApplication.isPlayingOrWillChangePlaymode) return;
            EditorApplication.update -= ResumeWhenReady;
            if (!string.IsNullOrEmpty(SessionState.GetString(PendingKey, "")))
                GetWindow<MountScaffoldWindow>("Create Mount").Run(Finish);
        }

        private static void Finish()
        {
            string json = SessionState.GetString(PendingKey, "");
            if (string.IsNullOrEmpty(json)) return;
            var pending = JsonUtility.FromJson<PendingMount>(json);
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(pending.scriptPath);
            var generatedType = script != null ? script.GetClass() : null;
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(pending.prefabGuid));
            var baseType = ValidatePrefab(source);
            string outputFolder = "";
            if (!string.IsNullOrEmpty(pending.prefabFolderGuid))
            {
                outputFolder = AssetDatabase.GUIDToAssetPath(pending.prefabFolderGuid);
                if (!IsAssetsFolder(outputFolder))
                    throw new InvalidOperationException("The selected prefab output folder is unavailable. Cancel pending placement and select another folder.");
            }
            if (generatedType == null || generatedType.FullName != pending.className
                || generatedType.IsAbstract || generatedType.BaseType != baseType)
                throw new InvalidOperationException("The generated class is unavailable. Check the Console and the script folder's assembly references.");

            string name = string.IsNullOrEmpty(pending.mountName) ? pending.className : pending.mountName;
            Scene scene = default;
            bool wantsScene = !string.IsNullOrEmpty(pending.sceneHandleData) || string.IsNullOrEmpty(outputFolder);
            if (wantsScene)
            {
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    var candidate = SceneManager.GetSceneAt(i);
                    string savedHandle = pending.sceneHandleData ?? "";
                    if (savedHandle.Length == 0) savedHandle = pending.sceneHandle.ToString();
                    if (candidate.isLoaded && SceneHandleData(candidate) == savedHandle)
                    {
                        scene = candidate;
                        break;
                    }
                }
                if (!scene.IsValid() && string.IsNullOrEmpty(outputFolder))
                    throw new InvalidOperationException("The original scene was closed. Cancel pending generation to keep the script.");
            }

            var mount = CreateMount(source, scene, pending.position, false, outputFolder, name, generatedType);
            SessionState.EraseString(PendingKey);
            if (wantsScene && !string.IsNullOrEmpty(outputFolder))
            {
                if (!scene.IsValid())
                    throw new InvalidOperationException("The prefab was saved. The original scene was closed before placement.");
                CreateMount(mount, scene, pending.position, true, "", name);
            }
        }


        private static Type ValidatePrefab(GameObject source)
        {
            if (source == null || !PrefabUtility.IsPartOfPrefabAsset(source) || source.transform.parent != null
                || !source.TryGetComponent<NetworkObject>(out _))
                throw new InvalidOperationException("Select a prefab with a NetworkObject on its root.");
            var pawns = source.GetComponents<UPawn>();
            if (pawns.Length != 1)
                throw new InvalidOperationException("The mount prefab must have exactly one pawn on its root.");
            return pawns[0].GetType();
        }

        private static bool IsAssetsFolder(string path)
        {
            return !string.IsNullOrEmpty(path) && (path == "Assets" || path.StartsWith("Assets/", StringComparison.Ordinal))
                && AssetDatabase.IsValidFolder(path);
        }

        private static GameObject CreateMount(GameObject source, Scene scene, Vector3 position, bool linked, string prefabFolder,
            string name, Type generatedType = null)
        {
            bool savePrefab = !string.IsNullOrEmpty(prefabFolder);
            string path = savePrefab ? PrefabPath(prefabFolder, name) : "";
            RequireUnusedPath(path);
            if (savePrefab) scene = EditorSceneManager.NewPreviewScene();

            GameObject instance = null;
            try
            {
                instance = (GameObject)PrefabUtility.InstantiatePrefab(source, scene);
                if (!linked)
                    PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.OutermostRoot, UnityEditor.InteractionMode.AutomatedAction);
                if (generatedType != null)
                    PrefabComponentReplacement.Replace(instance, source.GetComponent<UPawn>().GetType(), generatedType);
                instance.name = name;
                if (savePrefab)
                {
                    var saved = PrefabUtility.SaveAsPrefabAsset(instance, path, out bool success);
                    if (!success) throw new InvalidOperationException($"Unity could not save the mount prefab at {path}.");
                    Selection.activeObject = saved;
                    return saved;
                }
                instance.transform.position = position;
                if (linked)
                {
                    PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
                }
                Undo.RegisterCreatedObjectUndo(instance, "Create Mount");
                Selection.activeGameObject = instance;
                return instance;
            }
            catch
            {
                if (instance != null) DestroyImmediate(instance);
                throw;
            }
            finally
            {
                if (savePrefab) EditorSceneManager.ClosePreviewScene(scene);
            }
        }
    }
}
