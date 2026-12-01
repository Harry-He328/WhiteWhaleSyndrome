using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using WhiteWhale.Flow;

namespace WhiteWhale.FlowStudio
{
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class FlowEventRunner : MonoBehaviour
    {
        [Tooltip("运行时用的事件资产，构建后不再按名字去 Resources 里找。")]
        [SerializeField] private FlowEventAsset[] eventAssets;
        private FlowFileStore files;
        private FlowSession session;
        private readonly FlowProgress progress = new FlowProgress();
        private SceneFlowActions actions;
        private Scene[] scenes;
        private Font promptFont;
        private GUIStyle promptStyle;
        private GUIStyle keyStyle;
        private string feedback;
        private float feedbackUntil;
        public SessionStatus? Status => session?.Status;
        public string EventStatus { get; private set; }
        public string CurrentEventMessage => EventStatus ?? session?.Message;
        private FlowSession PromptSession => session?.RunningSessions().FirstOrDefault(s => s.Status == SessionStatus.Running &&
            (s.CurrentNode?.type == "wait_confirmation" || s.CurrentNode?.type == "choice"));
        private StudioNode PromptNode => PromptSession?.CurrentNode;
        public string ConfirmationText => PromptNode?.parameters.note;
        public FlowEventAsset[] Events { get => eventAssets; set => eventAssets = value; }

        public void StartFlow(params Scene[] bindingScenes)
        {
            scenes = bindingScenes;
            RestartEvent();
        }

        private void OnEnable()
        {
            PlayerPickup.ItemPickedUp += OnItemPickedUp;
            PlayerPickup.ItemPlaced += OnItemPlaced;
            ItemInteraction.Succeeded += OnItemUsed;
            WhiteWhale.Combat.Health.Damaged += OnDamaged;
            if (scenes != null) RestartEvent();
        }

        private void OnItemPickedUp(PlayerPickup player, GameObject item)
        {
            if (scenes != null && scenes.Contains(player.gameObject.scene))
                session?.ReceiveSignal(FlowSignals.ItemPickedUp, item, null, player.gameObject, item.transform.position);
        }
        private void OnItemPlaced(PlayerPickup player, GameObject item, GameObject target, Vector3 point) =>
            Dispatch(FlowSignals.ItemPlaced, player, item, target, point);
        private void OnItemUsed(PlayerPickup player, GameObject item, GameObject target, Vector3 point) =>
            Dispatch(FlowSignals.ItemUsed, player, item, target, point);
        private void Dispatch(string signal, PlayerPickup player, GameObject item, GameObject target, Vector3 point)
        {
            if (player != null && scenes != null && scenes.Contains(player.gameObject.scene))
                session?.ReceiveSignal(signal, item, target, player.gameObject, point);
        }
        private void OnDamaged(WhiteWhale.Combat.Health health)
        {
            if (scenes != null && scenes.Contains(health.gameObject.scene))
                session?.ReceiveSignal(FlowSignals.Damaged, health.gameObject, health.gameObject, null, health.transform.position);
        }

        private void Update()
        {
            if (session?.Status != SessionStatus.Running) return;
            session.Advance(Time.deltaTime);
            if (session.ExecutionError == null) return;
            EventStatus = session.ExecutionError;
            Debug.LogError(EventStatus, this);
            session.Stop();
        }

        public void Confirm()
        {
            if (PromptNode?.type == "wait_confirmation") ((SceneFlowActions)PromptSession.Actions).Confirm();
        }

        public void Choose(bool first)
        {
            if (PromptNode?.type == "choice") ((SceneFlowActions)PromptSession.Actions).Choose(first ? "first" : "second");
        }

        private void OnGUI()
        {
            if (Time.unscaledTime < feedbackUntil && !string.IsNullOrEmpty(feedback))
                GUI.Box(new Rect(16, 18, Mathf.Min(Screen.width - 32, 550), 52), feedback);
            var node = PromptNode;
            if (node == null || Event.current.type != EventType.Repaint) return;
            if (promptStyle == null)
            {
                promptFont = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "Noto Sans CJK SC", "Arial" }, 20);
                promptStyle = new GUIStyle(GUI.skin.label) { font = promptFont, fontSize = 21, wordWrap = true };
                promptStyle.normal.textColor = Color.white;
                keyStyle = new GUIStyle(promptStyle) { fontSize = 16 };
                keyStyle.normal.textColor = new Color(.77f, .89f, .91f);
            }
            var p = node.parameters;
            string text = string.IsNullOrWhiteSpace(p.speaker) ? p.note ?? "" : p.speaker + "：" + p.note;
            string keys = node.type == "choice" ? "1  " + p.firstChoice + "\n2  " + p.secondChoice : "Enter  继续";
            float width = Mathf.Min(Screen.width - 32, 620);
            float textHeight = string.IsNullOrWhiteSpace(text) ? 0 : promptStyle.CalcHeight(new GUIContent(text), width - 40) + 10;
            float keyHeight = keyStyle.CalcHeight(new GUIContent(keys), width - 40);
            var panel = new Rect((Screen.width - width) / 2, Mathf.Max(12, Screen.height - textHeight - keyHeight - 76),
                width, textHeight + keyHeight + 32);
            var color = GUI.color;
            GUI.color = new Color(.05f, .09f, .12f, .94f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = color;
            if (textHeight > 0) GUI.Label(new Rect(panel.x + 20, panel.y + 16, width - 40, textHeight), text, promptStyle);
            GUI.Label(new Rect(panel.x + 20, panel.y + 16 + textHeight, width - 40, keyHeight), keys, keyStyle);
        }

        public bool PublishSignal(string name, GameObject subject = null) =>
            isActiveAndEnabled && session?.ReceiveSignal(name, subject) == true;

        private SceneFlowActions CreateActions()
        {
            var bindings = new Dictionary<string, GameObject>();
            var players = new List<PlayerPickup>();
            foreach (var scene in (scenes ?? new[] { gameObject.scene }).Distinct())
            {
                if (!scene.isLoaded) continue;
                var roots = scene.GetRootGameObjects();
                players.AddRange(roots.SelectMany(root => root.GetComponentsInChildren<PlayerPickup>(true)));
                foreach (var binding in roots
                             .SelectMany(root => root.GetComponentsInChildren<FlowSceneBindings>(true))
                             .SelectMany(component => component.Objects))
                {
                    if (binding?.target == null || string.IsNullOrWhiteSpace(binding.key)) continue;
                    if (!bindings.TryAdd(binding.key, binding.target))
                        throw new InvalidOperationException("重复的场景绑定：" + binding.key);
                }
            }
            if (players.Count == 1) bindings[NodeParameters.PlayerObject] = players[0].gameObject;
            return new SceneFlowActions(new FlowActionContext(gameObject, (message, seconds) =>
            { feedback = message; feedbackUntil = Time.unscaledTime + seconds; }), files.ResolveAsset, bindings, progress);
        }

        private FlowSession CreateSession(FlowDocument document, SceneFlowActions handler)
        {
            var errors = FlowValidation.Check(document, files.Load, files.ResolveAsset);
            if (errors.Count != 0) throw new InvalidOperationException(string.Join("\n", errors));
            FlowDocument Load(string file)
            {
                var child = files.Load(file);
                handler.ValidateBindings(child);
                return child;
            }
            handler.ValidateBindings(document);
            var run = new FlowSession(document, Load, handler);
            if (run.ExecutionError != null) throw new InvalidOperationException(run.ExecutionError);
            return run;
        }

        public void RestartEvent()
        {
            StopSession();
            feedback = null;
            EventStatus = null;
            try
            {
                files = new FlowFileStore(FlowFileStore.DefaultRoot);
                files.RegisterRuntimeEvents(eventAssets);
                FlowFiles.CopyBundledFiles(files);
                if (files.StartupFile == null) return;
                var document = files.Load(files.StartupFile);
                if (document.kind != "main") throw new InvalidOperationException("入口必须是整体流程。");
                actions = CreateActions();
                session = CreateSession(document, actions);
            }
            catch (Exception error)
            {
                actions?.Stop();
                actions = null;
                EventStatus = "流程无法启动：" + error.Message;
                Debug.LogError(EventStatus, this);
            }
        }

        private void OnDisable()
        {
            PlayerPickup.ItemPickedUp -= OnItemPickedUp;
            PlayerPickup.ItemPlaced -= OnItemPlaced;
            ItemInteraction.Succeeded -= OnItemUsed;
            WhiteWhale.Combat.Health.Damaged -= OnDamaged;
            StopSession();
            if (promptFont != null) Destroy(promptFont);
            promptStyle = null;
            keyStyle = null;
        }

        private void StopSession()
        {
            session?.Stop();
            progress.ResetChallenge();
            session = null;
            actions = null;
        }
    }
}
