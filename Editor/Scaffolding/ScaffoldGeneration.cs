using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace UnscriptedEngine.Editor.Scaffolding
{
    /// <summary>Implemented by the optional UI Editor assembly.</summary>
    public interface IUIScaffoldBuilder
    {
        bool Build(ScaffoldPlan plan);
    }

    /// <summary>Two-phase generation: write source, then build assets after Unity compiles it.</summary>
    [InitializeOnLoad]
    public static class ScaffoldGeneration
    {
        private const string PendingKey = "UnscriptedEngine.Scaffold.Pending";
        private static double nextResumeCheck;
        public static bool HasPending => !string.IsNullOrEmpty(SessionState.GetString(PendingKey, ""));

        static ScaffoldGeneration()
        {
            if (HasPending) EditorApplication.update += ResumeWhenReady;
        }

        private static void ResumeWhenReady()
        {
            if (!HasPending)
            {
                EditorApplication.update -= ResumeWhenReady;
                return;
            }
            if (EditorApplication.timeSinceStartup < nextResumeCheck) return;
            nextResumeCheck = EditorApplication.timeSinceStartup + 0.5;
            ScaffoldPlan plan = GetReadyPlan();
            if (plan == null) return;
            EditorApplication.update -= ResumeWhenReady;
            Complete(plan);
        }

        public static void Start(ScaffoldPlan plan)
        {
            if (HasPending) throw new InvalidOperationException("Finish or cancel the pending generation first.");
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                throw new InvalidOperationException("Wait for Edit Mode and compilation to finish.");
            plan.Validate();
            ScaffoldPlan player = plan.PrototypePlayerPlan();
            ScaffoldPlan templatePlan = player ?? (!plan.scene && plan.ui == UIScaffoldKind.None ? plan : null);
            IPlayerScaffoldTemplate template = templatePlan == null ? null : CreateTemplate(templatePlan.templateType);
            if (template is IPlayerPrefabScaffoldTemplate prefabTemplate)
                PlayerPrefabScaffold.Validate(prefabTemplate);
            if (plan.ui != UIScaffoldKind.None) GetUIBuilder();
            if (plan.newPrototype)
            {
                if (player == null)
                    ScaffoldAssets.ValidateDefinition(AssetDatabase.LoadAssetAtPath<UPlayerDefinition>(plan.playerDefinitionPath));
                string[] conflicts = plan.OutputPaths().Where(path => File.Exists(path) || File.Exists(path + ".meta")).ToArray();
                if (conflicts.Length != 0)
                    throw new IOException("Choose an unused destination or change the names. Existing outputs:\n" + string.Join("\n", conflicts));
            }
            else if (!plan.ConfirmConflicts(plan.OutputPaths())) return;
            plan.EnsureOutputFolders();
            using (ScaffoldFileTransaction files = new ScaffoldFileTransaction())
            {
                WriteSources(plan, player == null ? template : null, files);
                if (player != null) WriteSources(player, template, files);
                SessionState.SetString(PendingKey, JsonUtility.ToJson(plan));
                files.Commit();
            }
            AssetDatabase.Refresh();
            // Skipping or rewriting identical source may not trigger a domain reload.
            EditorApplication.update -= ResumeWhenReady;
            EditorApplication.update += ResumeWhenReady;
        }

        private static void WriteSources(ScaffoldPlan plan, IPlayerScaffoldTemplate template, ScaffoldFileTransaction files)
        {
            string[] bases = plan.ui != UIScaffoldKind.None
                ? new[] { plan.ui == UIScaffoldKind.Canvas ? "UCanvasComponent" : "UWidgetComponent" }
                : plan.scene
                ? new[] { "UGameMode", "UGameInstance", "UGameState", "Unity.Netcode.NetworkManager" }
                : new[] { "UController", "UPawn" };
            if (template is IPlayerPrefabScaffoldTemplate sourceTemplate)
                bases = new[] { "global::" + sourceTemplate.ControllerBaseType.FullName.Replace('+', '.'),
                    "global::" + sourceTemplate.PawnBaseType.FullName.Replace('+', '.') };
            string[] prefixes = plan.Prefixes;
            for (int i = 0; i < prefixes.Length; i++)
            {
                string prefix = prefixes[i];
                string body = template == null ? "" : i == 0 ? template.ControllerBody : template.PawnBody;
                if (prefix == "GM" && plan.newPrototype && plan.startEditorSession)
                    body = "protected override void Start()\n{\n    base.Start();\n    TryStartEditorSession();\n}";
                string imports = "using UnscriptedEngine;\n" + (plan.ui != UIScaffoldKind.None ? "using UnscriptedEngine.UI;\n" : "");
                string path = plan.PathFor(prefix, "cs");
                if (plan.ShouldSkip(path)) continue;
                files.Capture(plan, path);
                using (var stream = new FileStream(path, plan.ShouldReplace(path) ? FileMode.Create : FileMode.CreateNew, FileAccess.Write))
                {
                    using (var writer = new StreamWriter(stream))
                    {
                        string className = $"{prefix}_{plan.name}";
                        string source = plan.ui == UIScaffoldKind.None
                            ? $"// Generated by UnscriptedEngine. Add gameplay in inherited lifecycle hooks.\n{imports}\nnamespace UnscriptedEngine.Prototypes.{plan.name}\n{{\n    public class {className} : {bases[i]}\n    {{\n{IndentBody(body)}\n    }}\n}}\n"
                            : $"// Generated by UnscriptedEngine. Add gameplay in inherited lifecycle hooks.\n{imports}\npublic class {className} : {bases[i]}\n{{\n{body}\n}}\n";
                        writer.Write(source);
                    }
                }
            }
        }

        private static string IndentBody(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return "";
            string[] lines = body.Replace("\r\n", "\n").Split('\n');
            return string.Join("\n", lines.Select(line => string.IsNullOrWhiteSpace(line) ? "" : "        " + line));
        }

        public static IPlayerScaffoldTemplate CreateTemplate(string typeName)
        {
            Type type = Type.GetType(typeName ?? "");
            if (type == null || !typeof(IPlayerScaffoldTemplate).IsAssignableFrom(type))
                throw new InvalidOperationException("Player template is unavailable. Restore its Editor assembly before retrying.");
            return (IPlayerScaffoldTemplate)Activator.CreateInstance(type);
        }

        private static IUIScaffoldBuilder GetUIBuilder()
        {
            Type type = TypeCache.GetTypesDerivedFrom<IUIScaffoldBuilder>()
                .FirstOrDefault(candidate => !candidate.IsAbstract && !candidate.IsInterface
                    && candidate.GetConstructor(Type.EmptyTypes) != null);
            if (type == null) throw new InvalidOperationException("UI scaffolding requires the UnscriptedEngine UI integration and Unity UI package.");
            return (IUIScaffoldBuilder)Activator.CreateInstance(type);
        }

        public static Type ResolveScript(ScaffoldPlan plan, string prefix)
        {
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(plan.PathFor(prefix, "cs"));
            return script == null ? null : script.GetClass();
        }

        public static void TryComplete()
        {
            ScaffoldPlan plan = GetReadyPlan();
            if (plan == null) return;
            EditorApplication.update -= ResumeWhenReady;
            Complete(plan);
        }

        private static ScaffoldPlan GetReadyPlan()
        {
            if (!HasPending || EditorApplication.isCompiling || EditorApplication.isUpdating
                || EditorApplication.isPlayingOrWillChangePlaymode) return null;
            ScaffoldPlan plan = JsonUtility.FromJson<ScaffoldPlan>(SessionState.GetString(PendingKey, ""));
            ScaffoldPlan player = plan.PrototypePlayerPlan();
            return ScriptsReady(plan) && (player == null || ScriptsReady(player)) ? plan : null;
        }

        private static void Complete(ScaffoldPlan plan)
        {
            try
            {
                if (!(plan.ui != UIScaffoldKind.None ? GetUIBuilder().Build(plan) : ScaffoldAssets.Build(plan))) return;
                SessionState.EraseString(PendingKey);
                Debug.Log($"UnscriptedEngine generated {plan.name} in {plan.OutputFolder}.");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Debug.LogError("Generation remains pending. Fix the error, then use Finish Pending Generation; or cancel it. Existing scripts are retained.");
            }
        }

        public static void Cancel()
        {
            SessionState.EraseString(PendingKey);
            EditorApplication.update -= ResumeWhenReady;
        }

        private static bool ScriptsReady(ScaffoldPlan plan) => plan.Prefixes.All(prefix => ResolveScript(plan, prefix) != null);
    }
}
