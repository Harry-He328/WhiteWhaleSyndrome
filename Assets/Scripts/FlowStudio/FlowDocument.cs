using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace WhiteWhale.FlowStudio
{
    [Serializable]
    public sealed class FlowDocument
    {
        public int version = 1;
        public string id = Guid.NewGuid().ToString("N");
        public string title = "新流程";
        public string kind = "event";
        public string entry;
        public List<StudioNode> nodes = new List<StudioNode>();
        public List<StudioEdge> edges = new List<StudioEdge>();
        public List<FlowPrefabInput> prefabInputs = new List<FlowPrefabInput>();
        public float panX = 55, panY = 95, zoom = 1;

        public StudioNode Find(string nodeId) => nodes.Find(node => node != null && node.id == nodeId);
        public StudioEdge Output(string nodeId, string port) => edges.Find(edge => edge?.from == nodeId && edge.port == port);
        public string ToJson() => JsonUtility.ToJson(this, true);
        public FlowDocument Clone() => FromJson(ToJson());
        public FlowPrefabInput FindPrefabInput(string inputId) => prefabInputs?.Find(input => input?.id == inputId);

        public string PrefabGuid(StudioNode node) => string.IsNullOrEmpty(node.parameters.prefabInput)
            ? node.parameters.prefabGuid : FindPrefabInput(node.parameters.prefabInput)?.guid;

        public static FlowDocument FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json) || !json.TrimStart().StartsWith("{"))
                throw new FormatException("无法读取流程文件，文件格式有误。");
            var document = JsonUtility.FromJson<FlowDocument>(json);
            if (document == null || document.version != 1) throw new FormatException("不支持此流程文件版本。");
            if (document.kind != "main" && document.kind != "event")
                throw new FormatException("无法识别此流程类型。");
            if (string.IsNullOrWhiteSpace(document.id) || document.nodes == null || document.edges == null)
                throw new FormatException("流程文件缺少必要数据。");
            document.prefabInputs ??= new List<FlowPrefabInput>();
            document.RemoveRetiredStageNodes();
            foreach (var node in document.nodes)
            {
                if (node == null) continue;
                node.MigrateLegacyTitle();
                if (node.parameters == null) continue;
                if (node.type == "wait_confirmation" && node.authoringType == "say") node.MigrateSayToDialogue();
                var p = node.parameters;
                if (string.IsNullOrEmpty(p.conditionKind))
                {
                    p.conditionKind = node.type == "branch" && !p.checkDistance ? "recorded" : "distance";
                    if (p.UsesSpatialSubject(node.type)) p.subject = NodeParameters.PlayerShip;
                }
                node.parameters.prefabGuid = document.PrefabGuid(node) ?? "";
                if (string.IsNullOrEmpty(node.authoringType) && p.subject == NodeParameters.PlayerShip && p.planarDistance)
                {
                    if (node.type == "wait_travel") node.authoringType = "sail";
                    if (node.type == "wait_region") node.authoringType = p.requireEntry ? "sail_into" : "sail_to";
                }
                if (node.type == "on_signal" && !p.executableTrigger && !string.IsNullOrEmpty(node.parameters.signal))
                {
                    if (string.IsNullOrEmpty(node.parameters.triggerDescription))
                        node.parameters.triggerDescription = FlowSignals.Label(node.parameters.signal) ?? node.parameters.signal;
                    node.parameters.signal = null;
                }
            }
            return document;
        }

        private void RemoveRetiredStageNodes()
        {
            foreach (var node in nodes.Where(node => node?.type == "stage").ToArray())
            {
                nodes.Remove(node);
                if (string.IsNullOrEmpty(node.id)) continue;
                string next = Output(node.id, "next")?.to;
                edges.RemoveAll(edge => edge?.from == node.id ||
                    (string.IsNullOrEmpty(next) && edge?.to == node.id));
                foreach (var edge in edges.Where(edge => edge?.to == node.id)) edge.to = next;
            }
        }

        public static FlowDocument Empty(string kind, string title)
        {
            var document = new FlowDocument { kind = kind, title = title };
            var start = document.Add("start", new Vector2(30, 70));
            var end = document.Add("end", new Vector2(360, 70));
            document.Connect(start.id, "next", end.id);
            return document;
        }

        public StudioNode Add(string type, Vector2 position)
        {
            var authoring = NodeCatalog.Authoring(type);
            if (authoring != null) type = authoring.operation;
            var spec = NodeCatalog.Get(type);
            if (spec == null || !spec.Allowed(kind)) throw new InvalidOperationException("当前流程不支持此节点类型。");
            var node = new StudioNode { type = type, Position = position };
            node.parameters.conditionKind = type == "branch" || type == "wait_condition" ? "choose" : "distance";
            node.parameters.executableTrigger = type == "on_signal";
            if (type == "wait_region")
            {
                node.parameters.placeRadius = true;
                node.parameters.radius = 3f;
                node.parameters.planarDistance = true;
            }
            if (type == "branch")
            {
                node.parameters.radius = 3f;
            }
            if (type == "wait_signal") node.parameters.signal = FlowSignals.ItemPickedUp;
            if (type == "wait_confirmation") node.parameters.note = "准备好后继续。";
            if (type == NodeCatalog.Dialogue) node.parameters.lines.Add(new DialogueLine());
            if (authoring != null)
            {
                node.authoringType = authoring.type;
                authoring.configure(node.parameters);
            }
            nodes.Add(node);
            if (type == "start" && string.IsNullOrEmpty(entry)) entry = node.id;
            return node;
        }

        public void Connect(string from, string port, string to)
        {
            var source = Find(from);
            var destination = Find(to);
            if (source == null || destination == null || from == to || destination.type == "start" || destination.type == "on_signal")
                throw new InvalidOperationException("无效的连接目标。");
            if (NodeCatalog.For(source)?.ports.Contains(port) != true)
                throw new InvalidOperationException("所选节点没有此分支。");
            if (CanReach(to, from, new HashSet<string>()))
                throw new InvalidOperationException("当前流程不支持循环连线。");
            edges.RemoveAll(edge => edge.from == from && edge.port == port);
            edges.Add(new StudioEdge { from = from, port = port, to = to });
        }

        private bool CanReach(string from, string target, HashSet<string> visited)
        {
            if (from == target) return true;
            if (!visited.Add(from)) return false;
            return edges.Where(edge => edge?.from == from).Any(edge => CanReach(edge.to, target, visited));
        }

        public bool CanReferenceOutput(string source, string consumer) =>
            source != consumer && CanReach(entry, source, new HashSet<string>()) &&
            CanReach(source, consumer, new HashSet<string>()) &&
            !CanReach(entry, consumer, new HashSet<string> { source });

        public bool CanConnect(string source, StudioNode target) => target != null && source != target.id &&
            target.type != "start" && target.type != "on_signal" && !CanReach(target.id, source, new HashSet<string>());

        public void ConnectRegionCenter(string sourceId, string targetId)
        {
            if (Find(sourceId)?.SpawnsObject != true || Find(targetId) is not StudioNode target || target.type != "wait_region")
                throw new InvalidOperationException("请将「生成结果」连接到「范围中心」。");
            var parameters = target.parameters;
            string reference = NodeParameters.SpawnOutput(sourceId);
            parameters.destinationPoint = "";
            parameters.target = reference;
            parameters.placeRadius = true;
        }
    }

    [Serializable]
    public sealed class FlowPrefabInput
    {
        public string id = Guid.NewGuid().ToString("N");
        public string label = "新共享物件";
        public string guid;
        public bool published;
    }

    [Serializable]
    public sealed class StudioNode
    {
        public string id = Guid.NewGuid().ToString("N");
        public string type;
        [SerializeField] private string title;
        public string remarks = "";
        public float x, y;
        public NodeParameters parameters = new NodeParameters();
        public List<PublishedFlowParameter> published = new List<PublishedFlowParameter>();
        public Vector2 Position { get => new Vector2(x, y); set { x = value.x; y = value.y; } }
        public string authoringType;
        public string Name => NodeCatalog.For(this)?.label ?? "未知节点";
        public bool SpawnsObject => type == "spawn";

        internal void MigrateLegacyTitle()
        {
            if (!string.IsNullOrWhiteSpace(title) && title != Name && title != remarks)
                remarks = string.IsNullOrEmpty(remarks) ? title : title + "\n" + remarks;
            title = null;
        }

        /// <summary>Old「角色说话」 nodes become one-line dialogues. A typed speaker name cannot point at an object, so it is kept in the remarks.</summary>
        internal void MigrateSayToDialogue()
        {
            var p = parameters;
            type = NodeCatalog.Dialogue;
            authoringType = null;
            p.lines = new List<DialogueLine> { new DialogueLine { text = p.note ?? "" } };
            p.choices = new List<DialogueChoice>();
            p.speakers = new List<string>();
            p.narration = string.IsNullOrWhiteSpace(p.speaker);
            if (!p.narration)
                remarks = "原说话人：" + p.speaker.Trim() + "（请重新连接说话者）" + (string.IsNullOrEmpty(remarks) ? "" : "\n" + remarks);
            p.speaker = null;
            p.note = null;
        }
    }

    [Serializable]
    public sealed class DialogueLine
    {
        public string text = "";
    }

    [Serializable]
    public sealed class DialogueChoice
    {
        // The id is the exit name, so editing the text keeps the wire.
        public string id = "c" + Guid.NewGuid().ToString("N").Substring(0, 8);
        public string text = "";
    }

    [Serializable]
    public sealed class FlowObjectInput
    {
        public string name, reference;
    }

    [Serializable]
    public sealed class NodeParameters
    {
        public const string SpawnOutputPrefix = "spawn:";
        public const string SignalObject = "signal:object";
        public const string SignalTarget = "signal:target";
        public const string SignalActor = "signal:actor";
        public const string SignalPoint = "signal:point";
        public const string MappedPoint = "signal:mapped";
        public static bool IsContext(string key) => key?.StartsWith("signal:", StringComparison.Ordinal) == true;
        public const string PlayerObject = "game:player";
        public const string PlayerShip = "player_ship";
        public const string EncounterInstance = "encounter:instance";
        public const string ConditionPrefix = "condition:";
        public const string ActionOutputPrefix = "action-result:";
        public static bool IsActionOutput(string key) => key?.StartsWith(ActionOutputPrefix, StringComparison.Ordinal) == true;
        public static string ConditionOutput(string id) => ConditionPrefix + id;
        public static string SpawnOutput(string id) => SpawnOutputPrefix + id;
        public static bool IsSpawnOutput(string reference) => reference?.StartsWith(SpawnOutputPrefix, StringComparison.Ordinal) == true;
        public static string SpawnNodeId(string reference) => reference.Substring(SpawnOutputPrefix.Length);
        // A speaker point inside the encounter released by node <id>: "speaker:<id>:<name>".
        public const string SpeakerOutputPrefix = "speaker:";
        public static string SpeakerOutput(string nodeId, string name) => SpeakerOutputPrefix + nodeId + ":" + name;
        public static bool IsSpeakerOutput(string reference) => reference?.StartsWith(SpeakerOutputPrefix, StringComparison.Ordinal) == true;
        public static string SpeakerNodeId(string reference)
        {
            string rest = reference.Substring(SpeakerOutputPrefix.Length);
            int split = rest.IndexOf(':');
            return split < 0 ? rest : rest.Substring(0, split);
        }
        public static string SpeakerName(string reference)
        {
            string rest = reference.Substring(SpeakerOutputPrefix.Length);
            int split = rest.IndexOf(':');
            return split < 0 ? "" : rest.Substring(split + 1);
        }

        public string target, item, destination;
        public string destinationPoint, sourcePoint, orientation;
        public string prefabGuid, prefabInput;
        public string placement = "anchor";
        public Vector3 placementOffset;
        public Vector3 destinationAngles;
        public Vector3 projectedAnchorOffset;
        public Vector3 spawnOriginOffset;
        public float spawnScale = 1f;
        public bool parentToTargetRoot;
        public bool planarDistance;
        public float radius = 1f;
        public float travelDistance = 1f;
        public float seconds = 1f;
        public string flag, eventFile, signal, triggerDescription, note, actionGuid;
        public string firstChoice, secondChoice, placeLabel;
        public bool placeRadius, checkDistance, customLocation;
        public bool value = true;
        public bool success = true;
        public string conditionKind, subject;
        public ItemLabel requiredLabel;
        public bool executableTrigger;
        // Encounter nodes: piece = block name inside the encounter prefab, pieceAction = its command or event.
        public string piece, pieceAction, speaker;
        public float aheadDistance = 50f;
        public string progressScope, progressKey, roleName;
        public string resultName;
        public string[] resultPorts;
        public List<FlowObjectInput> actionInputs;
        public bool keepAcrossRetry;
        public bool keepUntilRetry, requireEntry;
        // Dialogue: one speaker for now (stored as a list so more can be allowed later), the lines, and replies that become exits.
        public List<string> speakers = new List<string>();
        public bool narration;
        public List<DialogueLine> lines = new List<DialogueLine>();
        public List<DialogueChoice> choices = new List<DialogueChoice>();
        public string Speaker => speakers != null && speakers.Count > 0 ? speakers[0] : null;
        public bool HasNamedProgress => progressScope == "room" || progressScope == "challenge";
        public bool UsesSpatialSubject(string type) => type == "wait_near" || type == "wait_region" ||
            type == "wait_travel" || ((type == "branch" || type == "wait_condition") && conditionKind == "distance");

        public IEnumerable<string> ObjectReferences(string type)
        {
            if (UsesSpatialSubject(type)) yield return subject;
            if (type == NodeCatalog.EncounterAppear) yield return PlayerShip;
            if (type == "wait_near" || type == "wait_region") yield return target;
            if ((type == "branch" || type == "wait_condition") && (conditionKind == "distance" || conditionKind == "label")) yield return target;
            if (type == "transfer" || type == "run_action" || type == "wait_signal") yield return item;
            if (type == "wait_signal" || type == "on_signal" || type == "call_event") yield return target;
            if (type == "on_signal" || type == "call_event") yield return item;
            if (type == "on_signal" || type == "call_event") yield return destination;
            if (type == "transfer" || type == "spawn" || type == "run_action") yield return destination;
            if (type == "spawn" && placement == "projected") yield return orientation;
            if (type == "run_action" && actionInputs != null)
                foreach (var input in actionInputs) yield return input?.reference;
            if (type == NodeCatalog.Dialogue && !narration && speakers != null)
                foreach (var speakerReference in speakers) yield return speakerReference;
        }

        public void RemapObjects(string type, Func<string, string> remap)
        {
            if (type == "wait_near" || type == "wait_region") target = remap(target);
            if (UsesSpatialSubject(type)) subject = remap(subject);
            if ((type == "branch" || type == "wait_condition") && (conditionKind == "distance" || conditionKind == "label")) target = remap(target);
            if (type == "transfer" || type == "run_action" || type == "wait_signal") item = remap(item);
            if (type == "wait_signal" || type == "on_signal" || type == "call_event") target = remap(target);
            if (type == "on_signal" || type == "call_event") item = remap(item);
            if (type == "on_signal" || type == "call_event") destination = remap(destination);
            if (type == "transfer" || type == "spawn" || type == "run_action") destination = remap(destination);
            if (type == "spawn" && placement == "projected") orientation = remap(orientation);
            if (type == "run_action" && actionInputs != null)
                foreach (var input in actionInputs) if (input != null) input.reference = remap(input.reference);
            if (type == NodeCatalog.Dialogue && speakers != null)
                for (int i = 0; i < speakers.Count; i++) speakers[i] = remap(speakers[i]);
        }
    }

    public static class FlowSignals
    {
        public const string ItemPickedUp = "item_picked_up";
        public const string ItemUsed = "item_used", ItemPlaced = "item_placed", Damaged = "damaged";
        public const string RoomCompleted = "room_completed";
        public static readonly (string key, string label)[] Options = {
            (ItemPickedUp, "拾取物件"), (ItemPlaced, "放置物件"), (ItemUsed, "物件交互成功"), (Damaged, "对象受到伤害")
        };
        public static string Label(string id) => id == RoomCompleted ? "房间机关解开" : Options.FirstOrDefault(o => o.key == id).label;
        public static readonly (string key, string label)[] Roles = {
            (NodeParameters.SignalObject, "本次物件"), (NodeParameters.SignalTarget, "本次接收方"),
            (NodeParameters.SignalActor, "本次发起者"), (NodeParameters.SignalPoint, "本次发生位置"),
            (NodeParameters.MappedPoint, "对应位置")
        };
    }

    [Serializable]
    public sealed class StudioEdge
    {
        public string id = Guid.NewGuid().ToString("N");
        public string from, port, to;
    }

    public sealed class NodeSpec
    {
        public readonly string type, label, group, description;
        public readonly string[] ports, portLabels;
        public readonly Color color;
        public readonly string operation;
        public readonly Action<NodeParameters> configure;

        public NodeSpec(string type, string label, string group, string description, string color,
            string[] ports = null, string[] portLabels = null)
        {
            this.type = type; this.label = label; this.group = group; this.description = description;
            operation = type;
            ColorUtility.TryParseHtmlString(color, out this.color);
            this.ports = ports ?? new[] { "next" };
            this.portLabels = portLabels ?? new[] { "继续" };
        }

        public NodeSpec(string id, string label, string group, string description, NodeSpec underlying, Action<NodeParameters> configure)
        {
            type = id; this.label = label; this.group = group; this.description = description;
            operation = underlying.type; color = underlying.color; ports = underlying.ports; portLabels = underlying.portLabels;
            this.configure = configure;
        }

        public bool Allowed(string kind) =>
            kind == "event" || kind == "main";
    }

    public static class NodeCatalog
    {
        public static readonly NodeSpec[] All = {
            new NodeSpec(EncounterAppear, "放出遭遇", "遭遇", "在玩家船前方放出遭遇。玩家未理会就驶远时，遭遇收起并从本事件开头重新出现。", "#7FB6E8"),
            new NodeSpec(PieceCommand, "让积木执行指令", "遭遇", "让遭遇里的积木执行一条指令。同名积木一起执行。", "#7FB6E8"),
            new NodeSpec(WaitPiece, "等到积木发生某事", "遭遇", "遭遇出现后，这件事发生过就继续，提前发生也算。", "#7FB6E8"),
            new NodeSpec("start", "开始", "流程", "流程起点。", "#68C5A4"),
            new NodeSpec("call_event", "执行事件", "流程", "执行指定事件，按成功或失败继续。", "#B29BEA", new[]{"success","failure"}, new[]{"成功","失败"}),
            new NodeSpec("on_signal", "响应信号", "流程", "所属流程运行期间，信号匹配时独立运行指定事件。", "#B29BEA", Array.Empty<string>(), Array.Empty<string>()),
            new NodeSpec("end", "结束", "流程", "以选定结果结束当前流程。被其他流程执行时，结果决定后续分支。", "#68C5A4", Array.Empty<string>(), Array.Empty<string>()),
            new NodeSpec("wait_near", "等待靠近", "等待", "两个对象已在指定距离内时继续。", "#E1B96A"),
            new NodeSpec("wait_travel", "等待移动距离", "等待", "从此节点开始累计所选对象的路程。往返移动也计入。", "#E1B96A"),
            new NodeSpec("wait_region", "等待位于范围内", "等待", "对象位于指定范围内时继续。", "#E1B96A"),
            new NodeSpec("wait_condition", "等待条件成立", "等待", "持续检查条件，已满足时立即继续。", "#E1B96A"),
            new NodeSpec("delay", "等待时间", "等待", "经过设定时长后继续。设为 0 秒时直接继续。", "#E1B96A"),
            new NodeSpec("wait_signal", "等待交互信号", "等待", "从此步开始等待下一次匹配的信号。", "#E1B96A"),
            new NodeSpec(Dialogue, "对话", "玩家界面", "一个角色说一段话：气泡出现在说话者头顶，字逐个蹦出，玩家按 Enter 推进。结尾可给出选项，每个选项一个出口。", DialogueColor),
            new NodeSpec("wait_confirmation", "显示提示并等待确认", "玩家界面", "显示提示，玩家按 Enter 后继续。", "#E1B96A"),
            new NodeSpec("feedback", "非阻塞提示", "玩家界面", "显示限时文字并立即继续流程。", "#E1B96A"),
            new NodeSpec("choice", "玩家选择", "玩家界面", "在游戏中显示提示和两个选项。玩家按 1 或 2 进入对应分支。", "#E1B96A", new[]{"first","second"}, new[]{"选项一","选项二"}),
            new NodeSpec("branch", "条件分支", "分支", "到达节点时判断一次条件，立即进入「满足」或「不满足」分支。", "#E1B96A", new[]{"yes","no"}, new[]{"满足","不满足"}),
            new NodeSpec("set_flag", "记录结果", "分支", "记录「是」或「否」，供后续条件分支使用。", "#E1B96A"),
            new NodeSpec("spawn", "生成物件", "场景操作", "在指定位置生成物件。", "#B29BEA"),
            new NodeSpec("transfer", "移动物件", "场景操作", "将已有物件移到目标位置，并采用该位置的朝向。", "#B29BEA"),
            new NodeSpec("run_action", "执行玩法", "场景操作", "执行指定玩法，按成功或失败继续。", "#E78E83", new[]{"success","failure"}, new[]{"成功","失败"})
        };

        public const string EncounterAppear = "encounter_appear", PieceCommand = "piece_command", WaitPiece = "wait_piece";
        public const string Dialogue = "dialogue";
        private const string DialogueColor = "#E8A0BF";
        public const int MaxDialogueChoices = 9;

        public static string ChoiceLabel(NodeParameters p, int index)
        {
            var choice = p.choices != null && index >= 0 && index < p.choices.Count ? p.choices[index] : null;
            return choice != null && !string.IsNullOrWhiteSpace(choice.text) ? choice.text.Trim() : "选项 " + (index + 1);
        }
        public static NodeSpec Get(string type) => All.FirstOrDefault(spec => spec.type == type);

        private static NodeSpec Simple(string id, string operation, string label, string group, string help, Action<NodeParameters> configure) =>
            new NodeSpec(id, label, group, help, Get(operation), configure);

        private static IEnumerable<NodeSpec> PlannerNodes()
        {
            yield return Simple("sail", "wait_travel", "再航行一段路", "航行", "从这一步开始累计玩家船的航程，折返也计入。", p =>
            { p.subject = NodeParameters.PlayerShip; p.planarDistance = true; });
            foreach (bool enter in new[] { false, true })
                yield return Simple(enter ? "sail_into" : "sail_to", "wait_region", enter ? "等船驶入区域" : "等船到达区域",
                    "航行", enter ? "船从外面驶进来时继续；已在里面要先离开。" : "船在区域内就继续，提前到达也算。", p =>
                    { p.subject = NodeParameters.PlayerShip; p.planarDistance = true; p.requireEntry = enter; });
            foreach (var (id, phrase, signal) in new[] {
                ("pickup", "玩家拿起物件", FlowSignals.ItemPickedUp), ("place", "玩家放下物件", FlowSignals.ItemPlaced),
                ("use", "玩家使用物件成功", FlowSignals.ItemUsed), ("hurt", "玩家船受伤", FlowSignals.Damaged) })
                foreach (bool trigger in new[] { false, true })
                    yield return Simple((trigger ? "when_" : "until_") + id, trigger ? "on_signal" : "wait_signal",
                        trigger ? phrase + "时" : "等到" + phrase, trigger ? "发生时另起事件" : "等待玩家或船",
                        trigger ? "发生时启动所选事件，当前流程继续。" : "从这一步起等下一次发生，再继续。", p =>
                        { p.signal = signal; if (signal == FlowSignals.Damaged) p.target = NodeParameters.PlayerShip; });
            foreach (bool room in new[] { true, false })
            {
                string scope = room ? "room" : "challenge";
                foreach (var (id, operation, label) in new[] { ("mark", "set_flag", room ? "记下机关已解开" : "记下航次进度"),
                             ("if", "branch", room ? "如果机关已经解开" : "如果本航次已完成这件事"),
                             ("until", "wait_condition", room ? "等到机关解开" : "等到本航次完成这件事") })
                    yield return Simple(id + "_" + scope, operation, label, "游戏进度",
                        room ? "挑战重试后仍保留。填写同一名称即可读写同一条进度。" : "本次挑战内有效，重试时清除。", p =>
                        { p.conditionKind = "progress"; p.progressScope = scope; p.value = true; });
            }
            yield return Simple("when_room", "on_signal", "机关解开时", "发生时另起事件",
                "指定机关从未解开变为已解开时启动事件。已经解开的机关不会补发。", p =>
                { p.signal = FlowSignals.RoomCompleted; p.progressScope = "room"; });
            yield return Simple("place_prop", "spawn", "在指定位置生成物件", "场景物件",
                "选择物件和出现位置。物件可留到本次挑战结束。", p => p.keepUntilRetry = true);
            yield return Simple("give_room_item", "spawn", "给予房间解谜物件", "场景物件",
                "在指定位置放出一件解谜物件。挑战重试时沿用第一次发放的结果。", p => p.keepAcrossRetry = true);
            yield return Simple("move_prop", "transfer", "把已有物件移到指定位置", "场景物件",
                "移动场上已有的那一个物件。", p => { });
            yield return Simple("if_near", "branch", "如果两个物件靠得够近", "判断", "到达这一步时量一次距离，再走对应分支。", p => p.conditionKind = "distance");
            yield return Simple("if_label", "branch", "如果物件有这个标签", "判断", "检查所选物件当前是否有指定标签。", p => p.conditionKind = "label");
        }

        private static readonly NodeSpec[] planner = PlannerNodes().ToArray();
        public static NodeSpec Authoring(string type) => string.IsNullOrEmpty(type) ? null : planner.FirstOrDefault(s => s.type == type);
        public static bool Advanced(NodeSpec spec) => spec.type == spec.operation && planner.Any(s => s.operation == spec.type);
        public static IEnumerable<NodeSpec> Creation => planner.Concat(All.Where(s => !Advanced(s))).GroupBy(s => s.group)
            .SelectMany(group => group).Concat(All.Where(Advanced));

        public static string EndPort(StudioNode end) => !string.IsNullOrWhiteSpace(end.parameters.resultName)
            ? end.parameters.resultName : end.parameters.success ? "success" : "failure";
        public static string PortLabel(string port) => port switch { "success" => "成功", "failure" => "失败", "next" => "完成", _ => port };
        public static NodeSpec For(StudioNode node)
        {
            var spec = Authoring(node.authoringType) ?? Get(node.type);
            if (node.type == Dialogue)
            {
                var choices = node.parameters?.choices;
                if (spec == null || choices == null || choices.Count == 0) return spec;
                return new NodeSpec(spec.type, spec.label, spec.group, spec.description, DialogueColor,
                    choices.Select(choice => choice.id).ToArray(),
                    choices.Select((_, index) => ChoiceLabel(node.parameters, index)).ToArray());
            }
            var ports = node.parameters?.resultPorts;
            if (ports == null || ports.Length == 0 || (node.type != "call_event" && node.type != "run_action")) return spec;
            return new NodeSpec(spec.type, spec.label, spec.group, spec.description, "#B29BEA", ports, ports.Select(PortLabel).ToArray());
        }

        private static string Blank(string value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;

        public static string Summary(FlowDocument document, StudioNode node, Func<string, string> reference, Func<string, string> assetName)
        {
            var p = node.parameters;
            string At(string value) => string.IsNullOrEmpty(value) ? "未选择" : reference(value);
            if (Authoring(node.authoringType) != null)
            {
                switch (node.type)
                {
                    case "wait_travel": return $"再航行 {p.travelDistance:0.##} 米后继续";
                    case "on_signal" when p.signal == FlowSignals.RoomCompleted:
                        return (string.IsNullOrEmpty(p.progressKey) ? "未选机关" : p.progressKey) + "解开 → " +
                            (string.IsNullOrEmpty(p.eventFile) ? "选择事件" : p.eventFile);
                    case "set_flag": case "branch" when p.conditionKind == "progress": case "wait_condition": return string.IsNullOrWhiteSpace(p.progressKey) ? "请填写名称" : p.progressKey;
                    case "wait_signal": case "on_signal":
                        string what = p.signal == FlowSignals.Damaged ? "玩家船受到伤害" :
                            (p.signal == FlowSignals.ItemUsed ? "成功使用" : p.signal == FlowSignals.ItemPlaced ? "放下" : "拿起") +
                            (string.IsNullOrEmpty(p.item) ? "任意物件" : At(p.item)) +
                            (string.IsNullOrEmpty(p.target) ? "" : " · " + At(p.target));
                        return node.type == "on_signal" ? what + " → " + (string.IsNullOrEmpty(p.eventFile) ? "选择事件" : p.eventFile) : what + "后继续";
                }
            }
            switch (node.type)
            {
                case "call_event": return p.eventFile;
                case EncounterAppear: return (assetName(p.prefabGuid) ?? "未选遭遇") + $" · 船前方 {p.aheadDistance:0.##} 米";
                case PieceCommand: return Blank(p.piece, "未选积木") + " → " + Blank(p.pieceAction, "未选指令");
                case WaitPiece: return "等到 " + Blank(p.piece, "未选积木") + " · " + Blank(p.pieceAction, "未选事件");
                case Dialogue:
                    string who = p.narration ? "旁白" : string.IsNullOrEmpty(p.Speaker) ? "未连接说话者" : reference(p.Speaker);
                    string first = p.lines?.FirstOrDefault(line => !string.IsNullOrWhiteSpace(line?.text))?.text?.Trim() ?? "未填写台词";
                    if (first.Length > 26) first = first.Substring(0, 26) + "…";
                    int count = p.lines?.Count ?? 0;
                    return who + "：" + first + (count > 1 ? $"（共 {count} 句）" : "");
                case "on_signal": return string.Join(" → ", new[] { p.executableTrigger ? FlowSignals.Label(p.signal) : "设计备注 " + p.triggerDescription, p.eventFile }
                    .Where(value => !string.IsNullOrWhiteSpace(value)));
                case "wait_near": case "wait_region":
                    var source = NodeParameters.IsSpawnOutput(p.target) ? document.Find(NodeParameters.SpawnNodeId(p.target)) : null;
                    string target = source?.parameters != null ? assetName(document.PrefabGuid(source)) : null;
                    if (node.type == "wait_region" && !p.placeRadius) return target ?? At(p.target);
                    return (target ?? At(p.target)) + " · " + p.radius.ToString("0.##") + " 米";
                case "wait_travel": return p.travelDistance.ToString("0.##") + " 米";
                case "spawn":
                    string prefab = string.IsNullOrEmpty(p.prefabInput) ? assetName(p.prefabGuid) : document.FindPrefabInput(p.prefabInput)?.label;
                    return (prefab ?? "未选物件") + " → " + (string.IsNullOrWhiteSpace(p.placeLabel) ? At(p.destination) : p.placeLabel);
                case "transfer": return At(p.item) + " → " + (string.IsNullOrWhiteSpace(p.placeLabel) ? At(p.destination) : p.placeLabel);
                case "delay": return p.seconds.ToString("0.##") + " 秒";
                case "wait_signal": return FlowSignals.Label(p.signal) ?? "未选玩家操作";
                case "wait_confirmation": case "choice": case "feedback": return p.note;
                case "set_flag": return p.value ? "是" : "否";
                case "branch" when p.conditionKind == "distance": case "wait_condition" when p.conditionKind == "distance":
                    return At(p.subject) + " ↔ " + At(p.target) + " · " + p.radius.ToString("0.##") + " 米";
                case "branch" when p.conditionKind == "label": case "wait_condition" when p.conditionKind == "label":
                    return At(p.target) + " · " + p.requiredLabel;
                case "branch": return p.flag?.StartsWith(NodeParameters.ConditionPrefix, StringComparison.Ordinal) == true
                    ? document.Find(p.flag.Substring(NodeParameters.ConditionPrefix.Length))?.Name : p.flag;
                case "run_action": return assetName(p.actionGuid) ?? "未选玩法";
                case "end": return PortLabel(EndPort(node));
                default: return NodeCatalog.Get(node.type)?.description;
            }
        }
    }
}
