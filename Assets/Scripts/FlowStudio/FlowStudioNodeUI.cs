using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WhiteWhale.Flow;

namespace WhiteWhale.FlowStudio
{
    public sealed partial class FlowStudioUI
    {
        private void BuildNodeFields(VisualElement fields, StudioNode node)
        {
            var p = node.parameters;
            if (NodeCatalog.Authoring(node.authoringType) != null)
            {
                BuildPlannerFields(fields, node);
                return;
            }
            switch (node.type)
            {
                case NodeCatalog.EncounterAppear:
                    // The prefab decides which speaker points this node offers as wires, so the card is rebuilt.
                    ResourceField(fields, "遭遇", p.prefabGuid, false, value => { p.prefabGuid = value; BuildGraph(); });
                    PositiveNumber(fields, "出现在船前方（米）", p.aheadDistance, value => p.aheadDistance = value);
                    fields.Add(Text("遭遇里的积木、说话点、刷新距离和消失距离在预制体上设置。每个说话点在节点右侧有一个出口，可拉线到「对话」。", "muted wrap"));
                    break;
                case NodeCatalog.Dialogue: BuildDialogueFields(fields, node); break;
                case NodeCatalog.PieceCommand: case NodeCatalog.WaitPiece:
                    BuildPieceFields(fields, node);
                    break;
                case "call_event":
                    BuildEventPicker(fields, node);
                    if (!string.IsNullOrEmpty(p.eventFile))
                        fields.Add(Button("同步事件出口", () => Try(() => { var ports = EventPorts(p.eventFile);
                            Edit(() => SetResultPorts(node, ports)); RefreshAll(); })));
                    var inputs = new Foldout { text = "这个事件要用到的物件和位置" };
                    fields.Add(inputs);
                    OptionalObject(inputs, "物件", node, p.item, value => p.item = value);
                    OptionalObject(inputs, "作用目标", node, p.target, value => p.target = value);
                    OptionalObject(inputs, "对应位置", node, p.destination, value => p.destination = value);
                    break;
                case "on_signal":
                    Bool(fields, "启用信号响应", p.executableTrigger, value => { Edit(() => p.executableTrigger = value); BuildInspector(); });
                    if (p.executableTrigger)
                    {
                        BuildSignalField(fields, node);
                        OptionalObject(fields, "对应位置", node, p.destination, value => p.destination = value);
                    }
                    else Field(fields, "设计备注", p.triggerDescription ?? "", value => Edit(() => p.triggerDescription = value), true);
                    BuildEventPicker(fields, node);
                    break;
                case "wait_near":
                    BuildDistanceFields(fields, node);
                    break;
                case "wait_travel":
                    ObjectField(fields, "移动对象", node, p.subject, value => p.subject = value);
                    PositiveNumber(fields, "累计移动距离（米）", p.travelDistance, value => p.travelDistance = value);
                    Bool(fields, "仅计算水平距离", p.planarDistance, value => Edit(() => p.planarDistance = value));
                    break;
                case "wait_region": BuildRegionFields(fields, node); break;
                case "delay": PositiveNumber(fields, "时长（秒）", p.seconds, value => p.seconds = value, true); break;
                case "wait_signal": BuildSignalField(fields, node); break;
                case "wait_confirmation":
                    Field(fields, "提示内容", p.note, value => Edit(() => p.note = value), true);
                    break;
                case "feedback":
                    Field(fields, "反馈内容", p.note ?? "", value => Edit(() => p.note = value), true);
                    PositiveNumber(fields, "显示时长（秒）", p.seconds, value => p.seconds = value);
                    break;
                case "choice":
                    Field(fields, "提示内容", p.note, value => Edit(() => p.note = value), true);
                    Field(fields, "选项一", p.firstChoice, value => Edit(() => p.firstChoice = value));
                    Field(fields, "选项二", p.secondChoice, value => Edit(() => p.secondChoice = value));
                    break;
                case "spawn": BuildSpawnFields(fields, node); break;
                case "transfer":
                    MoveFields(fields, node);
                    BuildLocationAdjustment(fields, node, p.destination);
                    break;
                case "run_action": BuildActionFields(fields, node); break;
                case "set_flag":
                    ChoiceField(fields, "记录范围", p.progressScope ?? "", new[] { ("", "本流程"),
                        ("challenge", "本次挑战"), ("room", "房间进度（跨重试）") }, value => p.progressScope = value);
                    if (p.HasNamedProgress) Field(fields, "进度名称", p.progressKey ?? "", value => Edit(() => p.progressKey = value.Trim()));
                    ChoiceField(fields, "结果", p.value ? "yes" : "no",
                        new[] { ("yes", "是"), ("no", "否") }, value => p.value = value == "yes");
                    break;
                case "branch": case "wait_condition": BuildConditionFields(fields, node); break;
                case "end":
                    Field(fields, "返回名称（可选）", p.resultName ?? "", value => Edit(() => p.resultName = value.Trim()));
                    ChoiceField(fields, VisibleDocument.kind == "event" ? "事件结果" : "流程结果", p.success ? "success" : "failure",
                        new[] { ("success", "成功"), ("failure", "失败") }, value => p.success = value == "success");
                    break;
            }
        }

        /// <summary>Pieces of the encounter this event releases, read from the prefab.</summary>
        private WhiteWhale.Encounters.FlowPiece[] EncounterPieces()
        {
            var appear = VisibleDocument.nodes.FirstOrDefault(n => n?.type == NodeCatalog.EncounterAppear);
            return appear != null && Files.ResolveAsset(appear.parameters.prefabGuid) is GameObject prefab
                ? WhiteWhale.Encounters.FlowPiece.In(prefab).ToArray() : Array.Empty<WhiteWhale.Encounters.FlowPiece>();
        }

        private void BuildPieceFields(VisualElement fields, StudioNode node)
        {
            var p = node.parameters;
            bool command = node.type == NodeCatalog.PieceCommand;
            var pieces = EncounterPieces();
            if (pieces.Length == 0)
            {
                fields.Add(Text("先在流程里「放出遭遇」并选好遭遇预制体，这里才能选积木。", "muted wrap"));
                return;
            }
            var groups = pieces.GroupBy(piece => piece.PieceName).ToArray();
            ChoiceField(fields, "积木", p.piece, groups.Select(group => (group.Key, group.Count() > 1
                    ? group.Key + " ×" + group.Count() : group.Key + " · " + group.First().KindLabel)).Prepend(("", "选择积木")),
                value => { p.piece = value; p.pieceAction = ""; });
            var chosen = groups.FirstOrDefault(group => group.Key == p.piece)?.ToArray();
            if (chosen == null) return;
            var options = chosen.Select(piece => command ? piece.Commands : piece.Awaitable)
                .Aggregate((IEnumerable<string>)null, (all, next) => all == null ? next : all.Intersect(next)).ToArray();
            ChoiceField(fields, command ? "指令" : "等哪件事", p.pieceAction,
                options.Select(option => (option, option)).Prepend(("", command ? "选择指令" : "选择事件")),
                value => p.pieceAction = value);
            if (chosen.Length > 1)
                fields.Add(Text(command ? "同名的 " + chosen.Length + " 块积木会一起执行。" : "任意一块发生过就继续。", "muted wrap"));
            else if (!command)
                fields.Add(Text(chosen[0].Conditions.Contains(p.pieceAction) ? "这个状态此刻成立就继续。" :
                    "遭遇出现后这件事发生过就继续，提前发生也算。", "muted wrap"));
        }

        private void BuildDialogueFields(VisualElement fields, StudioNode node)
        {
            var p = node.parameters;
            p.lines ??= new List<DialogueLine>();
            p.choices ??= new List<DialogueChoice>();
            p.speakers ??= new List<string>();

            void Rebuild() { BuildGraph(); BuildInspector(); }

            Bool(fields, "旁白（不显示气泡，字幕在屏幕下方）", p.narration, value =>
            {
                Edit(() => { p.narration = value; if (value) p.speakers.Clear(); });
                Rebuild();
            });
            if (!p.narration)
            {
                fields.Add(Text("说话者", "picker-label"));
                if (!string.IsNullOrEmpty(p.Speaker))
                {
                    fields.Add(Text(ReferenceLabel(p.Speaker), "wrap"));
                    fields.Add(Button("断开说话者", () => { Edit(() => p.speakers.Clear()); Rebuild(); }, "quiet"));
                }
                else
                    fields.Add(Text("从「放出遭遇」的说话点，或「生成物件」的「生成结果」，拉一根线到节点左侧的「说话者」。", "muted wrap"));
                bool wired = NodeParameters.IsSpeakerOutput(p.Speaker) || NodeParameters.IsSpawnOutput(p.Speaker);
                ObjectField(fields, "或选择已有对象", node, wired ? null : p.Speaker,
                    value => { p.speakers = new List<string> { value }; wires.MarkDirtyRepaint(); }, placeholder: "选择场景对象");
                fields.Add(Text("气泡位置和嗓音在对象的「说话点」组件上设置；没有说话点时，气泡出现在模型顶部。", "muted wrap"));
            }

            fields.Add(Text("台词", "group-label"));
            for (int i = 0; i < p.lines.Count; i++)
            {
                int index = i;
                var line = p.lines[index] ??= new DialogueLine();
                var text = Field(fields, "第 " + (index + 1) + " 句", line.text ?? "", value => Edit(() => line.text = value), true);
                text.name = "dialogue-line-" + index;
                var row = Box("row"); fields.Add(row);
                var up = Button("上移", () => { Edit(() => { p.lines.RemoveAt(index); p.lines.Insert(index - 1, line); }); BuildInspector(); }, "small");
                up.SetEnabled(index > 0); row.Add(up);
                var down = Button("下移", () => { Edit(() => { p.lines.RemoveAt(index); p.lines.Insert(index + 1, line); }); BuildInspector(); }, "small");
                down.SetEnabled(index < p.lines.Count - 1); row.Add(down);
                var remove = Button("删除", () => { Edit(() => p.lines.RemoveAt(index)); BuildInspector(); }, "small");
                remove.SetEnabled(p.lines.Count > 1); row.Add(remove);
            }
            var addLine = Button("＋ 添加句子", () =>
            {
                Edit(() => p.lines.Add(new DialogueLine()));
                BuildInspector();
                inspector.schedule.Execute(() => inspector.Q<TextField>("dialogue-line-" + (p.lines.Count - 1))?.Focus());
            }, "quiet");
            addLine.name = "dialogue-add-line";
            fields.Add(addLine);

            fields.Add(Text("结尾选项（可选）", "group-label"));
            if (p.choices.Count == 0)
                fields.Add(Text("没有选项时，说完走「完成」出口。添加选项后，每个选项是一个出口，玩家按数字键选择。", "muted wrap"));
            for (int i = 0; i < p.choices.Count; i++)
            {
                int index = i;
                var choice = p.choices[index] ??= new DialogueChoice();
                Field(fields, "选项 " + (index + 1), choice.text ?? "", value => Edit(() => choice.text = value.Trim()));
                fields.Add(Button("删除选项 " + (index + 1), () =>
                {
                    Edit(() =>
                    {
                        p.choices.RemoveAt(index);
                        var exit = Document.Output(node.id, choice.id);
                        // The last reply's wire becomes the plain 「完成」 exit again.
                        if (exit != null && p.choices.Count == 0 && Document.Output(node.id, "next") == null) exit.port = "next";
                        else Document.edges.RemoveAll(edge => edge.from == node.id && edge.port == choice.id);
                    });
                    Rebuild();
                }, "small"));
            }
            if (p.choices.Count < NodeCatalog.MaxDialogueChoices)
                fields.Add(Button("＋ 添加选项", () =>
                {
                    Edit(() =>
                    {
                        var added = new DialogueChoice();
                        p.choices.Add(added);
                        // The first reply takes over the existing 「完成」 wire.
                        if (p.choices.Count == 1 && Document.Output(node.id, "next") is StudioEdge done) done.port = added.id;
                    });
                    Rebuild();
                }, "quiet"));
        }

        private void BuildPlannerFields(VisualElement fields, StudioNode node)
        {
            var p = node.parameters;
            switch (node.type)
            {
                case "spawn":
                    BuildSpawnFields(fields, node, true);
                    break;
                case "transfer":
                    MoveFields(fields, node);
                    break;
                case "wait_travel":
                    PositiveNumber(fields, "航行多少米", p.travelDistance, value => p.travelDistance = value);
                    break;
                case "wait_region":
                    BuildRegionFields(fields, node, true);
                    break;
                case "wait_signal": case "on_signal":
                    if (p.signal == FlowSignals.RoomCompleted) ProgressName(fields, p);
                    else if (p.signal != FlowSignals.Damaged)
                        OptionalObject(fields, "哪个物件", node, p.item, value => p.item = value,
                            p.signal == FlowSignals.ItemPickedUp ? AcceptsPickup : null, "任意物件");
                    if (p.signal == FlowSignals.ItemUsed || p.signal == FlowSignals.ItemPlaced)
                        OptionalObject(fields, p.signal == FlowSignals.ItemUsed ? "用在哪里" : "放到哪里", node, p.target,
                            value => p.target = value, placeholder: "任意目标");
                    if (node.type == "on_signal")
                    {
                        BuildEventPicker(fields, node);
                        var mapping = new Foldout { text = "传给事件的位置", value = !string.IsNullOrEmpty(p.destination) };
                        OptionalObject(mapping, "对应位置", node, p.destination, value => p.destination = value);
                        fields.Add(mapping);
                    }
                    break;
                case "branch" when p.conditionKind == "distance":
                    ObjectField(fields, "第一个物件", node, p.subject, value => p.subject = value, other: p.target);
                    ObjectField(fields, "第二个物件", node, p.target, value => p.target = value, other: p.subject);
                    PositiveNumber(fields, "相距不超过（米）", p.radius, value => p.radius = value);
                    break;
                case "branch" when p.conditionKind == "label":
                    BuildLabelFields(fields, node);
                    break;
                case "set_flag": case "branch": case "wait_condition":
                    ProgressName(fields, p);
                    break;
            }
        }

        private void ProgressName(VisualElement fields, NodeParameters p)
        {
            var names = VisibleDocument.nodes.Select(n => n.parameters)
                .Where(other => other != p && other.progressScope == p.progressScope && !string.IsNullOrWhiteSpace(other.progressKey))
                .Select(other => other.progressKey).Distinct().OrderBy(key => key).ToArray();
            Field(fields, p.progressScope == "room" ? "机关名称" : "哪件事", p.progressKey ?? "", value => Edit(() => p.progressKey = value.Trim()));
            if (names.Length != 0)
                fields.Add(Button("从本图已用名称选择", () => OpenPicker("选择名称", names.Select(name =>
                    new PickerOption(name, name, "")), "暂无名称", key => { Edit(() => p.progressKey = key); BuildInspector(); })));
        }

        private void BuildSignalField(VisualElement fields, StudioNode node)
        {
            var p = node.parameters;
            ChoiceField(fields, "信号", p.signal, FlowSignals.Options.Prepend(("", "选择信号")).ToArray(),
                value => p.signal = value);
            if (p.signal == FlowSignals.ItemPickedUp)
            {
                ObjectField(fields, "拾取对象（可选）", node, p.item, value => p.item = value,
                    accepts: AcceptsPickup, placeholder: "任意物件");
                if (!string.IsNullOrEmpty(p.item)) fields.Add(Button("不限物件", () =>
                {
                    Edit(() => p.item = "");
                    BuildInspector();
                }, "quiet"));
            }
            else OptionalObject(fields, "指定物件", node, p.item, value => p.item = value);
            OptionalObject(fields, "指定接收方", node, p.target, value => p.target = value);
        }

        private void OptionalObject(VisualElement fields, string label, StudioNode node, string current, Action<string> assign,
            Func<string, GameObject, bool> accepts = null, string placeholder = "未指定")
        {
            ObjectField(fields, label, node, current, assign, accepts, placeholder: placeholder);
            if (!string.IsNullOrEmpty(current)) fields.Add(Button("清除" + label, () => { Edit(() => assign("")); BuildInspector(); }));
        }

        private void BuildDistanceFields(VisualElement fields, StudioNode node)
        {
            var p = node.parameters;
            ObjectField(fields, "对象 A", node, p.subject, value => p.subject = value, other: p.target);
            ObjectField(fields, "对象 B", node, p.target, value => p.target = value, other: p.subject);
            PositiveNumber(fields, "距离上限（米）", p.radius, value => p.radius = value);
            Bool(fields, "仅计算水平距离", p.planarDistance, value => Edit(() => p.planarDistance = value));
        }

        private void BuildRegionFields(VisualElement fields, StudioNode node, bool ship = false)
        {
            var p = node.parameters;
            if (!ship)
            {
                ObjectField(fields, "检测对象", node, p.subject, value => p.subject = value);
                ChoiceField(fields, "通过时机", p.requireEntry ? "enter" : "inside", new[] { ("inside", "位于范围内即可"),
                    ("enter", "从外部进入时") }, value => p.requireEntry = value == "enter");
            }
            if (!p.placeRadius)
                fields.Add(Text("旧范围无法转换，请重新设置范围中心和半径。", "muted wrap"));
            if (NodeParameters.IsSpawnOutput(p.target))
            {
                var source = VisibleDocument.Find(NodeParameters.SpawnNodeId(p.target));
                string name = source?.SpawnsObject == true ? AssetLabel(VisibleDocument.PrefabGuid(source)) ?? source.Name : "生成节点不可用";
                fields.Add(Text("范围中心", "picker-label"));
                fields.Add(Text(name, "wrap"));
                fields.Add(Button("断开范围中心", () =>
                {
                    Edit(() => ClearRegionCenter(node));
                    wires.MarkDirtyRepaint();
                    BuildInspector();
                }, "quiet"));
            }
            else
            {
                if (!ship && VisibleDocument.kind == "event")
                    fields.Add(Text("将「生成结果」拖到「范围中心」，即可使用生成物件的位置。", "muted wrap"));
                LocationField(fields, "中心位置", node, p.target, reference =>
                    {
                        p.target = reference;
                        p.placeRadius = true;
                        ResetLegacyDestination(p);
                    },
                    sceneOnly: !ship);
            }
            PositiveNumber(fields, "半径（米）", p.radius, value => { p.radius = value; p.placeRadius = true; });
            BuildLocationAdjustment(fields, node, p.target);
        }

        private void BuildConditionFields(VisualElement fields, StudioNode node)
        {
            var p = node.parameters;
            var recorded = VisibleDocument.nodes.Where(candidate => candidate.type == "set_flag" &&
                VisibleDocument.CanReferenceOutput(candidate.id, node.id))
                .Select(candidate => (NodeParameters.ConditionOutput(candidate.id), candidate.Name + " · " + NodeReferenceDetail(candidate))).ToArray();
            ChoiceField(fields, "条件", p.conditionKind, new[] { ("choose", "选择条件"), ("distance", "两对象间距"),
                ("label", "物件具有标签"), ("recorded", "已记录结果"), ("progress", "命名进度") }, value =>
                { p.conditionKind = value; if (value == "progress" && !p.HasNamedProgress) p.progressScope = "room"; });
            if (p.conditionKind == "choose") return;
            if (p.conditionKind == "progress")
            {
                ChoiceField(fields, "读取范围", p.progressScope, new[] { ("challenge", "本次挑战"), ("room", "房间进度") }, value => p.progressScope = value);
                Field(fields, "进度名称", p.progressKey ?? "", value => Edit(() => p.progressKey = value.Trim()));
                Bool(fields, "期望值", p.value, value => Edit(() => p.value = value));
                return;
            }
            if (p.conditionKind == "label")
            {
                BuildLabelFields(fields, node);
                return;
            }
            if (p.conditionKind == "distance")
            {
                BuildDistanceFields(fields, node);
                return;
            }
            if (recorded.Length == 0)
            {
                fields.Add(Text("暂无结果可选。请在此节点之前添加「记录结果」。", "muted wrap"));
                return;
            }
            ChoiceField(fields, "结果来源", p.flag, recorded.Prepend(("", "选择记录节点")), value => p.flag = value);
            fields.Add(Text("结果为「是」时，进入「满足」分支。", "muted wrap"));
        }

        private void BuildLabelFields(VisualElement fields, StudioNode node)
        {
            var p = node.parameters;
            ObjectField(fields, "物件", node, p.target, value => p.target = value);
            ChoiceField(fields, "标签", p.requiredLabel.ToString(), Enum.GetValues(typeof(ItemLabel)).Cast<ItemLabel>()
                .Select(label => (label.ToString(), typeof(ItemLabel).GetField(label.ToString())
                    .GetCustomAttributes(typeof(InspectorNameAttribute), false).OfType<InspectorNameAttribute>()
                    .FirstOrDefault()?.displayName ?? label.ToString())).ToArray(),
                value => p.requiredLabel = (ItemLabel)Enum.Parse(typeof(ItemLabel), value));
        }

        private void MoveFields(VisualElement fields, StudioNode node)
        {
            var p = node.parameters;
            ObjectField(fields, "移动哪个物件", node, p.item, value => p.item = value, other: p.destination);
            LocationField(fields, "移到哪里", node, p.destination, reference =>
            {
                p.destination = reference;
                ResetLegacyDestination(p);
            }, other: p.item);
        }

        private void BuildSpawnFields(VisualElement fields, StudioNode node, bool simple = false)
        {
            var p = node.parameters;
            if (!simple) Field(fields, "实例名称", p.roleName ?? "", value => Edit(() => p.roleName = value.Trim()));
            if (!simple) ChoiceField(fields, "物件保留到", p.keepAcrossRetry ? "room" : p.keepUntilRetry ? "challenge" : "session",
                new[] { ("session", "本流程清理"), ("challenge", "本次挑战重试"), ("room", "房间进度（跨重试）") },
                value => { p.keepAcrossRetry = value == "room"; p.keepUntilRetry = value == "challenge"; });
            if (p.keepAcrossRetry && !simple) Field(fields, "唯一物件名称", p.progressKey ?? "", value => Edit(() => p.progressKey = value.Trim()));
            string guid = VisibleDocument.PrefabGuid(node);
            ResourceField(fields, "物件", guid, false, value =>
            {
                if (value == guid && string.IsNullOrEmpty(p.sourcePoint)) return;
                p.prefabInput = "";
                p.prefabGuid = value;
                p.sourcePoint = "";
                p.spawnOriginOffset = Vector3.zero;
            });
            var shared = VisibleDocument.FindPrefabInput(p.prefabInput);
            if (shared != null) fields.Add(Text("共享物件「" + shared.label + "」。更换物件仅影响当前节点。", "muted wrap"));
            LocationField(fields, "放置位置", node, p.destination, reference =>
            {
                p.destination = reference;
                ResetLegacyDestination(p);
            });

            if (simple)
            {
                var details = new Foldout { text = "给这个物件起名" };
                Field(details, "图中名称", p.roleName ?? "", value => Edit(() => p.roleName = value.Trim()));
                fields.Add(details);
                return;
            }
            BuildExistingPlacement(fields, node);
            if (p.placement != "projected") BuildLocationAdjustment(fields, node, p.destination);
        }

        private void BuildLocationAdjustment(VisualElement fields, StudioNode node, string reference)
        {
            if (string.IsNullOrEmpty(reference)) return;
            var p = node.parameters;
            bool spawn = node.type == "spawn";
            bool range = node.type == "wait_region";
            bool adjusting = spawn ? p.placement == "relative" : p.customLocation;
            if (adjusting)
            {
                if (!range)
                    Field(fields, "位置名称（可选）", p.placeLabel, value =>
                    {
                        Edit(() => p.placeLabel = value.Trim());
                        BuildInspector();
                        inspector.Q<Foldout>("position-preview")?.SetValueWithoutNotify(true);
                    });
                BuildOffset(fields, p);
            }
            var adjust = Button(adjusting ? "重置位置" : "调整位置", () =>
            {
                Edit(() =>
                {
                    if (spawn) p.placement = adjusting ? "anchor" : "relative";
                    else p.customLocation = !adjusting;
                    p.placementOffset = Vector3.zero;
                    if (adjusting)
                    {
                        p.placeLabel = "";
                        ResetLegacyDestination(p);
                    }
                });
                BuildInspector();
                if (!adjusting && !range) inspector.Q<Foldout>("position-preview")?.SetValueWithoutNotify(true);
            }, "quiet");
            if (adjusting) adjust.tooltip = range ? "清除偏移，恢复范围中心。" : "清除偏移和自定义名称，恢复所选位置。";
            fields.Add(adjust);
        }

        private static void ResetLegacyDestination(NodeParameters parameters)
        {
            parameters.destinationPoint = "";
            parameters.destinationAngles = Vector3.zero;
            parameters.projectedAnchorOffset = Vector3.zero;
        }

        private void BuildExistingPlacement(VisualElement fields, StudioNode node)
        {
            var p = node.parameters;
            var options = new Foldout { text = "摆放设置" };
            fields.Add(options);
            ChoiceField(options, "布置方式", p.placement, new[] { ("anchor", "对齐定位点"), ("relative", "相对定位点偏移"),
                ("projected", "按对象朝向投影") }, value => p.placement = value);
            if (p.placement == "projected")
            {
                options.Add(Text("水平位置随朝向参照移动，高度由「放置位置」决定。", "muted wrap"));
                ObjectField(options, "朝向参照", node, p.orientation, value => p.orientation = value, placeholder: "选择参照对象");
                BuildOffset(options, p);
                options.Add(Button("改为固定位置", () =>
                {
                    Edit(() =>
                    {
                        p.placement = "anchor";
                        p.orientation = "";
                        p.placementOffset = Vector3.zero;
                        ResetLegacyDestination(p);
                    });
                    BuildInspector();
                }));
            }
            PositiveNumber(options, "缩放倍数", p.spawnScale, value => p.spawnScale = value);
            Bool(options, "跟随目标根对象", p.parentToTargetRoot, value => Edit(() => p.parentToTargetRoot = value));
        }

        private void BuildOffset(VisualElement fields, NodeParameters p)
        {
            var adjust = new Label();
            adjust.AddToClassList("muted");
            adjust.AddToClassList("wrap");
            adjust.text = p.placement == "projected" ?
                "偏移以朝向参照为准。正值表示向右、向上或向前。" :
                "偏移以所选位置的朝向为准。正值表示向右、向上或向前。";
            fields.Add(adjust);
            FloatField OffsetField(string name, float value, Func<float, Vector3> position)
            {
                var field = new FloatField(name) { value = value, isDelayed = true };
                field.AddToClassList("parameter");
                field.RegisterValueChangedCallback(evt =>
                {
                    if (!float.IsFinite(evt.newValue))
                    {
                        field.SetValueWithoutNotify(evt.previousValue);
                        return;
                    }
                    Edit(() => p.placementOffset = position(evt.newValue));
                    RefreshPlacementPreview();
                });
                fields.Add(field);
                return field;
            }
            var right = OffsetField("左右偏移（米）", p.placementOffset.x, value =>
                new Vector3(value, p.placementOffset.y, p.placementOffset.z));
            OffsetField("高度偏移（米）", p.placementOffset.y, value =>
                new Vector3(p.placementOffset.x, value, p.placementOffset.z));
            var forward = OffsetField("前后偏移（米）", p.placementOffset.z, value =>
                new Vector3(p.placementOffset.x, p.placementOffset.y, value));
            if (p.placement != "projected" && refreshPlacementPreview != null) placementPicked = offset =>
            {
                Edit(() => p.placementOffset = new Vector3(offset.x, p.placementOffset.y, offset.y));
                right.SetValueWithoutNotify(offset.x);
                forward.SetValueWithoutNotify(offset.y);
                RefreshPlacementPreview();
            };
        }

        private void BuildActionFields(VisualElement fields, StudioNode node)
        {
            var p = node.parameters;
            ResourceField(fields, "玩法", p.actionGuid, true, value =>
            {
                if (p.actionGuid == value) return;
                p.actionGuid = value;
                SetResultPorts(node, (Files.ResolveAsset(value) as FlowAction)?.ResultPorts);
                p.actionInputs = null;
                p.item = "";
                p.destination = "";
            });
            if (Files.ResolveAsset(p.actionGuid) is not FlowAction action) return;
            foreach (string key in action.AdditionalInputs)
            {
                var input = p.actionInputs?.Find(i => i?.name == key);
                ObjectField(fields, key, node, input?.reference, value =>
                {
                    if (input == null)
                    {
                        input = new FlowObjectInput { name = key };
                        (p.actionInputs ??= new System.Collections.Generic.List<FlowObjectInput>()).Add(input);
                    }
                    input.reference = value;
                });
            }
            if (!string.IsNullOrWhiteSpace(action.Description)) fields.Add(Text(action.Description, "muted wrap"));
            if (!string.IsNullOrEmpty(action.SubjectLabel))
                ObjectField(fields, action.SubjectLabel, node, p.item, value => p.item = value,
                    accepts: (key, item) => AcceptsAction(key, item, p.actionGuid, action, false));
            if (!string.IsNullOrEmpty(action.TargetLabel))
            {
                ObjectField(fields, action.TargetLabel, node, p.destination, value => p.destination = value,
                    accepts: (key, item) => AcceptsAction(key, item, p.actionGuid, action, true), other: p.item,
                    placeholder: "选择" + action.TargetLabel, empty: "暂无符合该玩法要求的目标。");
            }
        }

        private void PositiveNumber(VisualElement fields, string label, float value, Action<float> assign, bool allowZero = false)
        {
            var field = new FloatField(label) { value = value, isDelayed = true };
            field.AddToClassList("parameter");
            fields.Add(field);
            var error = Text("", "inline-error wrap");
            error.style.display = DisplayStyle.None;
            fields.Add(error);
            field.RegisterValueChangedCallback(evt =>
            {
                float next = evt.newValue;
                if (!float.IsFinite(next) || (allowZero ? next < 0 : next <= 0))
                {
                    field.SetValueWithoutNotify(evt.previousValue);
                    error.text = allowZero ? "请输入大于或等于 0 的数值。" : "请输入大于 0 的数值。";
                    error.style.display = DisplayStyle.Flex;
                    return;
                }
                error.style.display = DisplayStyle.None;
                Edit(() => assign(next));
            });
        }

        private void BuildPrefabInputs()
        {
            var list = new Foldout { text = "共享物件", value = false };
            inspector.Add(list);
            foreach (var input in Document.prefabInputs)
            {
                Field(list, "名称", input.label, value => Edit(() => input.label = value));
                ResourceField(list, "物件", input.guid, false, value => input.guid = value);
                Bool(list, "允许在事件属性中编辑", input.published, value => Edit(() => input.published = value));
                if (!Document.nodes.Any(node => node.parameters.prefabInput == input.id))
                    list.Add(Button("移除「" + input.label + "」", () => { Edit(() => Document.prefabInputs.Remove(input)); BuildInspector(); }));
            }
            list.Add(Button("添加共享物件", () =>
            {
                Edit(() => Document.prefabInputs.Add(new FlowPrefabInput()));
                BuildInspector();
            }));
        }
    }
}
