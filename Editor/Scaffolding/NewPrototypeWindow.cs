using UnityEditor;
using UnityEngine;

namespace UnscriptedEngine.Editor.Scaffolding
{
    public sealed class NewPrototypeWindow : ScaffoldWindow
    {
        [SerializeField] private UPlayerDefinition existingPlayer;
        [SerializeField] private int templateIndex = -1;
        [SerializeField] private bool advanced;
        [SerializeField] private string sceneNameOverride = "";
        [SerializeField] private string playerNameOverride = "";
        [SerializeField] private string playerFolderOverride = "";
        [SerializeField] private bool startEditorSession = true;
        [SerializeField] private bool addToBuildScenes;

        private PlayerTemplatePicker templates;
        protected override bool GeneratesScene => true;
        protected override string Heading => "New Prototype";
        protected override string DefaultOutputFolder => "Assets/Prototypes";
        protected override string FolderLabel => "Parent folder";
        protected override string GenerateLabel => "Create Prototype";

        [MenuItem("Tools/UnscriptedEngine/Gameplay/New Prototype...")]
        public static void Open() => GetWindow<NewPrototypeWindow>("New Prototype");

        protected override void OnEnable()
        {
            base.OnEnable();
            templates = new PlayerTemplatePicker();
            if (templateIndex < 0) templateIndex = templates.PreferredIndex();
        }

        protected override void DrawOptions(ScaffoldPlan plan)
        {
            string prototypeName = plan.name;
            existingPlayer = (UPlayerDefinition)EditorGUILayout.ObjectField(
                "Reuse player (optional)", existingPlayer, typeof(UPlayerDefinition), false);
            if (existingPlayer == null) plan.templateType = templates.Draw(ref templateIndex);

            advanced = EditorGUILayout.Foldout(advanced, "Advanced", true);
            if (advanced)
            {
                sceneNameOverride = EditorGUILayout.TextField("Scene name override", sceneNameOverride);
                if (existingPlayer == null)
                {
                    playerNameOverride = EditorGUILayout.TextField("Player name override", playerNameOverride);
                    playerFolderOverride = EditorGUILayout.TextField("Player subfolder override", playerFolderOverride);
                }
                startEditorSession = EditorGUILayout.Toggle("Start session in Play Mode", startEditorSession);
                addToBuildScenes = EditorGUILayout.Toggle("Add to global build scene list", addToBuildScenes);
            }

            plan.newPrototype = true;
            plan.subfolder = prototypeName;
            plan.name = string.IsNullOrWhiteSpace(sceneNameOverride) ? prototypeName : sceneNameOverride;
            plan.startEditorSession = startEditorSession;
            plan.addToBuildScenes = addToBuildScenes;
            if (existingPlayer != null)
                plan.playerDefinitionPath = AssetDatabase.GetAssetPath(existingPlayer);
            else
            {
                plan.prototypePlayerName = string.IsNullOrWhiteSpace(playerNameOverride) ? prototypeName + "Player" : playerNameOverride;
                plan.prototypePlayerSubfolder = string.IsNullOrWhiteSpace(playerFolderOverride) ? plan.prototypePlayerName : playerFolderOverride;
            }
        }
    }
}
