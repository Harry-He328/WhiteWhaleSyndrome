using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhiteWhale.Flow;

namespace WhiteWhale.FlowStudio
{
    public sealed class FlowIssue
    {
        public FlowDocument Document { get; }
        public StudioNode Node { get; }
        public string File { get; }
        public string Message { get; }

        public FlowIssue(FlowDocument document, StudioNode node, string file, string message)
        {
            Document = document;
            Node = node;
            File = file;
            Message = message;
        }

        public override string ToString() => (Document?.title ?? "流程") +
            (Node == null ? "" : " / " + Node.Name) + "：" + Message;
    }

    public static class FlowValidation
    {
        public static List<string> Check(FlowDocument document, Func<string, FlowDocument> load = null,
            Func<string, UnityEngine.Object> resolveAsset = null) =>
            CheckDetails(document, load, resolveAsset).Select(issue => issue.ToString()).ToList();

        public static List<FlowIssue> CheckDetails(FlowDocument document, Func<string, FlowDocument> load,
            Func<string, UnityEngine.Object> resolveAsset, Func<FlowDocument, StudioNode, IEnumerable<string>> extra = null)
        {
            var issues = new List<FlowIssue>();
            CheckDocument(document, null, load, resolveAsset, extra, new HashSet<string>(), issues);
            return issues;
        }

        private static void CheckDocument(FlowDocument doc, string file, Func<string, FlowDocument> load,
            Func<string, UnityEngine.Object> resolve, Func<FlowDocument, StudioNode, IEnumerable<string>> extra,
            HashSet<string> active, List<FlowIssue> issues)
        {
            void Add(StudioNode node, string message) => issues.Add(new FlowIssue(doc, node, file, message));
            if (doc?.nodes == null || doc.edges == null || doc.version != 1 || (doc.kind != "event" && doc.kind != "main"))
            { Add(null, "流程格式无效。"); return; }
            if (active.Count >= 16 || !active.Add(doc.id)) { Add(null, "事件引用存在循环或超过层数限制。"); return; }
            try
            {
                if (doc.nodes.Count > 1000) { Add(null, "单个流程最多支持 1000 个节点。"); return; }
                var ids = new HashSet<string>();
                foreach (var input in doc.prefabInputs ?? Enumerable.Empty<FlowPrefabInput>())
                    if (input == null || string.IsNullOrWhiteSpace(input.id) || !ids.Add(input.id))
                        Add(null, "共享物件的编号为空或重复。");
                ids.Clear();
                foreach (var node in doc.nodes)
                {
                    if (node?.parameters == null || string.IsNullOrWhiteSpace(node.id) || !ids.Add(node.id))
                    { Add(node, "节点数据缺失或重复。"); continue; }
                    var spec = NodeCatalog.For(node);
                    if (spec == null || !spec.Allowed(doc.kind)) { Add(node, "当前流程不支持此节点类型。"); continue; }
                    foreach (string message in ParameterIssues(doc, node, resolve)) Add(node, message);
                    if (extra != null)
                        foreach (string message in extra(doc, node)) Add(node, message);
                    if (node.type != "call_event" && !(node.type == "on_signal" && node.parameters.executableTrigger)) continue;
                    try
                    {
                        if (string.IsNullOrWhiteSpace(node.parameters.eventFile))
                        { Add(node, "请选择事件。"); continue; }
                        string childFile = FlowFileStore.FileName(node.parameters.eventFile);
                        if (load == null) continue;
                        var child = load(childFile);
                        if (child?.kind != "event") Add(node, "请选择事件流程。");
                        else
                        {
                            if (node.type == "call_event" && child.nodes.Where(n => n.type == "end").Any(n => !spec.ports.Contains(NodeCatalog.EndPort(n))))
                                Add(node, "事件返回名称已变更，请同步事件出口并连接下一步。");
                            CheckDocument(child, childFile, load, resolve, extra, active, issues);
                        }
                    }
                    catch (Exception exception) { Add(node, exception.Message); }
                }

                if (doc.Find(doc.entry)?.type != "start" || doc.nodes.Count(node => node?.type == "start") != 1)
                    Add(null, "请保留一个「开始」节点。");
                var ports = new HashSet<(string, string)>();
                foreach (var edge in doc.edges)
                {
                    var source = edge == null ? null : doc.Find(edge.from);
                    var target = edge == null ? null : doc.Find(edge.to);
                    if (source == null || target == null || target.type == "start" || target.type == "on_signal" ||
                        NodeCatalog.For(source)?.ports.Contains(edge.port) != true || !ports.Add((edge.from, edge.port)))
                        Add(source, "请重新连接无效或重复的路线。");
                }

                var reached = new HashSet<string>();
                var visiting = new HashSet<string>();
                bool cycle = false;
                void Visit(string id)
                {
                    if (visiting.Contains(id)) { cycle = true; return; }
                    if (doc.Find(id) == null || !reached.Add(id)) return;
                    visiting.Add(id);
                    foreach (var edge in doc.edges.Where(edge => edge?.from == id)) Visit(edge.to);
                    visiting.Remove(id);
                }
                Visit(doc.entry);
                var appear = doc.nodes.Where(n => n?.type == NodeCatalog.EncounterAppear).ToArray();
                if (appear.Length > 1) Add(appear[1], "一个事件只能放出一个遭遇。需要多个遭遇时，拆成子事件。");
                foreach (var node in doc.nodes.Where(node => node?.parameters != null))
                {
                    if ((node.type == NodeCatalog.PieceCommand || node.type == NodeCatalog.WaitPiece) &&
                        (appear.Length == 0 || !doc.CanReferenceOutput(appear[0].id, node.id)))
                        Add(node, "请先经过「放出遭遇」，再使用遭遇里的积木。");
                    if (node.type != "on_signal" && !reached.Contains(node.id)) Add(node, "此节点未接入流程，请连接前一个节点。");
                    var spec = NodeCatalog.For(node);
                    if (spec != null)
                        for (int index = 0; index < spec.ports.Length; index++)
                            if (!ports.Contains((node.id, spec.ports[index])))
                                Add(node, "请为「" + spec.portLabels[index] + "」选择下一步。");
                    foreach (string reference in node.parameters.ObjectReferences(node.type).Where(NodeParameters.IsSpawnOutput))
                    {
                        string producer = NodeParameters.SpawnNodeId(reference);
                        if (doc.Find(producer)?.SpawnsObject != true || !doc.CanReferenceOutput(producer, node.id))
                            Add(node, "部分分支在此节点执行前尚未生成所选物件。请调整连线或重新选择。");
                    }
                    foreach (string reference in node.parameters.ObjectReferences(node.type).Where(NodeParameters.IsSpeakerOutput))
                    {
                        string producer = NodeParameters.SpeakerNodeId(reference);
                        if (doc.Find(producer)?.type != NodeCatalog.EncounterAppear || !doc.CanReferenceOutput(producer, node.id))
                            Add(node, "部分分支在此节点执行前遭遇尚未出现。请调整连线或重新连接说话者。");
                    }
                    foreach (string reference in node.parameters.ObjectReferences(node.type).Where(NodeParameters.IsActionOutput))
                    {
                        string id = reference.Substring(NodeParameters.ActionOutputPrefix.Length);
                        if (doc.Find(id)?.type != "run_action" || !doc.CanReferenceOutput(id, node.id)) Add(node, "此处无法引用所选玩法的输出。");
                    }
                    if ((node.type == "branch" || node.type == "wait_condition") && node.parameters.conditionKind == "recorded" &&
                        node.parameters.flag?.StartsWith(NodeParameters.ConditionPrefix, StringComparison.Ordinal) == true)
                    {
                        string producer = node.parameters.flag.Substring(NodeParameters.ConditionPrefix.Length);
                        if (doc.Find(producer)?.type != "set_flag" || !doc.CanReferenceOutput(producer, node.id))
                            Add(node, "请在到达此节点的每条分支上先记录结果。");
                    }
                }
                if (cycle) Add(null, "流程存在循环连线，请调整连接顺序。");
            }
            finally { active.Remove(doc.id); }
        }

        public static List<string> ParameterIssues(FlowDocument doc, StudioNode node, Func<string, UnityEngine.Object> resolve)
        {
            var errors = new List<string>();
            var p = node.parameters;
            bool Missing(string value) => string.IsNullOrWhiteSpace(value);
            bool Positive(float value) => float.IsFinite(value) && value > 0;
            bool ValidOffset() => float.IsFinite(p.placementOffset.x) && float.IsFinite(p.placementOffset.y) &&
                float.IsFinite(p.placementOffset.z);
            void Require(bool condition, string message) { if (!condition) errors.Add(message); }
            GameObject Prefab(string reference) => resolve != null && NodeParameters.IsSpawnOutput(reference) &&
                doc.Find(NodeParameters.SpawnNodeId(reference)) is StudioNode source && source.SpawnsObject
                ? resolve(doc.PrefabGuid(source)) as GameObject : null;

            void CheckPoint(GameObject owner, string point, string field)
            {
                if (owner != null && FlowAnchor.Find(owner.transform, point) == null)
                    errors.Add(field + "已不可用，请重新选择。");
            }

            if (p.UsesSpatialSubject(node.type)) Require(!Missing(p.subject), "请选择检测对象。");
            if (node.type == "set_flag" && p.HasNamedProgress || node.type == "spawn" && p.keepAcrossRetry && node.authoringType != "give_room_item")
                Require(!Missing(p.progressKey), "请填写用于重试识别的名称。");
            switch (node.type)
            {
                case NodeCatalog.EncounterAppear:
                    Require(!Missing(p.prefabGuid), "请选择遭遇。");
                    Require(Positive(p.aheadDistance), "出现距离须大于 0 米。");
                    if (resolve != null && !Missing(p.prefabGuid))
                        Require(resolve(p.prefabGuid) is GameObject encounter && encounter.GetComponent<WhiteWhale.Encounters.Encounter>() != null,
                            "所选预制体不是遭遇。请在根节点添加「遭遇」组件。");
                    break;
                case NodeCatalog.PieceCommand: case NodeCatalog.WaitPiece:
                    bool command = node.type == NodeCatalog.PieceCommand;
                    Require(!Missing(p.piece), "请选择积木。");
                    Require(!Missing(p.pieceAction), command ? "请选择指令。" : "请选择要等的事。");
                    var appearNode = doc.nodes.FirstOrDefault(n => n?.type == NodeCatalog.EncounterAppear);
                    if (resolve == null || Missing(p.piece) || appearNode == null ||
                        !(resolve(appearNode.parameters.prefabGuid) is GameObject encounterPrefab)) break;
                    var pieces = WhiteWhale.Encounters.FlowPiece.Named(encounterPrefab, p.piece).ToArray();
                    if (pieces.Length == 0) { errors.Add("遭遇里没有名为「" + p.piece + "」的积木。"); break; }
                    if (!Missing(p.pieceAction))
                        Require(pieces.All(piece => (command ? piece.Commands : piece.Awaitable).Contains(p.pieceAction)),
                            "「" + p.piece + "」不支持「" + p.pieceAction + "」。");
                    break;
                case NodeCatalog.Dialogue:
                    Require(p.lines != null && p.lines.Count > 0, "请至少添加一句台词。");
                    if (p.lines != null)
                        for (int i = 0; i < p.lines.Count; i++)
                            Require(!Missing(p.lines[i]?.text), "第 " + (i + 1) + " 句还没有填写。");
                    Require(p.narration || !Missing(p.Speaker), "请连接说话者，或设为旁白。");
                    Require(p.narration || p.speakers == null || p.speakers.Count <= 1, "一个对话节点只能有一个说话者。");
                    if (p.choices != null)
                    {
                        Require(p.choices.Count <= NodeCatalog.MaxDialogueChoices, "最多 " + NodeCatalog.MaxDialogueChoices + " 个选项。");
                        for (int i = 0; i < p.choices.Count; i++)
                            Require(!Missing(p.choices[i]?.text), "第 " + (i + 1) + " 个选项还没有填写。");
                        Require(p.choices.Select(c => c?.id).Distinct().Count() == p.choices.Count &&
                            p.choices.All(c => !Missing(c?.id)), "选项数据重复，请删除后重新添加。");
                        var texts = p.choices.Where(c => !Missing(c?.text)).Select(c => c.text.Trim()).ToArray();
                        Require(texts.Distinct().Count() == texts.Length, "选项文字不能重复。");
                    }
                    if (!p.narration && resolve != null && NodeParameters.IsSpeakerOutput(p.Speaker) &&
                        doc.Find(NodeParameters.SpeakerNodeId(p.Speaker)) is StudioNode releaser &&
                        releaser.type == NodeCatalog.EncounterAppear && resolve(releaser.parameters.prefabGuid) is GameObject speakerOwner)
                        Require(WhiteWhale.Dialogue.SpeakerPoint.Find(speakerOwner, NodeParameters.SpeakerName(p.Speaker)) != null,
                            "遭遇里没有名为「" + NodeParameters.SpeakerName(p.Speaker) + "」的说话点，请重新连接。");
                    break;
                case "wait_near":
                case "branch" when p.conditionKind == "distance":
                case "wait_condition" when p.conditionKind == "distance":
                    Require(!Missing(p.target), "请选择对象 B。");
                    Require(Missing(p.subject) || p.target != p.subject, "请选择两个不同的对象。");
                    Require(Positive(p.radius), "距离上限须大于 0 米。");
                    break;
                case "wait_travel":
                    Require(Positive(p.travelDistance), "累计移动距离须大于 0 米。");
                    break;
                case "wait_region":
                    Require(!Missing(p.target), "请连接范围中心或选择场景位置。");
                    if (p.placeRadius)
                    {
                        Require(Positive(p.radius), "半径须大于 0 米。");
                        Require(!p.customLocation || ValidOffset(), "中心位置的偏移无效。");
                        CheckPoint(Prefab(p.target), p.destinationPoint, "中心位置");
                        break;
                    }
                    var regionOwner = Prefab(p.target);
                    if (regionOwner != null)
                        Require(FlowAnchor.Find(regionOwner.transform, p.destinationPoint)?.GetComponent<FlowRegion>() != null,
                            "原范围不可用，请重新设置中心位置和半径。");
                    break;
                case "delay":
                    Require(float.IsFinite(p.seconds) && p.seconds >= 0, "时长须大于或等于 0 秒。");
                    break;
                case "feedback":
                    Require(!Missing(p.note) && Positive(p.seconds), "请填写反馈内容和有效的显示时长。");
                    break;
                case "wait_signal": case "on_signal" when p.executableTrigger:
                    Require(FlowSignals.Label(p.signal) != null, "请选择交互信号。");
                    if (p.signal == FlowSignals.RoomCompleted) Require(!Missing(p.progressKey), "请填写机关名称。");
                    break;
                case "choice":
                    Require(!Missing(p.note), "请填写提示内容。");
                    Require(!Missing(p.firstChoice), "请填写选项一。");
                    Require(!Missing(p.secondChoice), "请填写选项二。");
                    Require(Missing(p.firstChoice) || Missing(p.secondChoice) || p.firstChoice.Trim() != p.secondChoice.Trim(),
                        "选项一和选项二不能相同。");
                    break;
                case "branch" when p.conditionKind == "label": case "wait_condition" when p.conditionKind == "label":
                    Require(!Missing(p.target) && Enum.IsDefined(typeof(ItemLabel), p.requiredLabel), "请选择物件和标签。");
                    break;
                case "branch" when p.conditionKind == "progress": case "wait_condition" when p.conditionKind == "progress":
                    Require(p.HasNamedProgress && !Missing(p.progressKey), "请选择进度范围并填写名称。");
                    break;
                case "branch": case "wait_condition":
                    if (p.conditionKind != "recorded") { errors.Add("请选择条件。"); break; }
                    Require(!Missing(p.flag), "请选择结果来源。");
                    break;
                case "spawn":
                    string guid = doc.PrefabGuid(node);
                    Require(!Missing(guid), "请选择物件。");
                    Require(!Missing(p.destination), "请选择放置位置。");
                    Require(p.placement == "anchor" || p.placement == "relative" || p.placement == "projected", "请选择有效的摆放方式。");
                    Require(Positive(p.spawnScale) && ValidOffset(), "位置偏移或缩放倍数无效。");
                    if (p.placement == "projected") Require(!Missing(p.orientation), "请选择朝向参照。");
                    if (resolve != null && !Missing(guid))
                    {
                        var prefab = resolve(guid) as GameObject;
                        Require(prefab != null, "所选物件不可用，请重新选择。");
                        CheckPoint(prefab, p.sourcePoint, "原摆放位置");
                    }
                    CheckPoint(Prefab(p.destination), p.destinationPoint, "放置位置");
                    break;
                case "transfer":
                    Require(!Missing(p.item), "请选择物件。");
                    Require(!Missing(p.destination), "请选择目标位置。");
                    Require(Missing(p.item) || p.item != p.destination, "目标位置不能与物件自身重合。");
                    Require(!p.customLocation || ValidOffset(), "目标位置的偏移无效。");
                    CheckPoint(Prefab(p.destination), p.destinationPoint, "目标位置");
                    break;
                case "run_action":
                    Require(!Missing(p.actionGuid), "请选择玩法。");
                    if (resolve != null && !Missing(p.actionGuid))
                    {
                        var action = resolve(p.actionGuid) as FlowAction;
                        Require(action != null, "所选玩法不可用，请重新选择。");
                        if (action == null) break;
                        foreach (string key in action.AdditionalInputs)
                            Require(!Missing(p.actionInputs?.Find(i => i?.name == key)?.reference), "请选择「" + key + "」。");
                        Require(action.ResultPorts.All(NodeCatalog.For(node).ports.Contains), "玩法出口已变更，请重新选择玩法。");
                        if (!string.IsNullOrEmpty(action.SubjectLabel))
                        {
                            Require(!Missing(p.item), "请选择「" + action.SubjectLabel + "」。");
                            var prefab = Prefab(p.item);
                            if (prefab != null) Require(action.AcceptsSubject(prefab), "所选物件无法执行此玩法。");
                        }
                        if (!string.IsNullOrEmpty(action.TargetLabel))
                        {
                            Require(!Missing(p.destination), "请选择「" + action.TargetLabel + "」。");
                            var prefab = Prefab(p.destination);
                            if (prefab != null) Require(action.AcceptsTarget(prefab), "所选位置无法执行此玩法。");
                        }
                    }
                    break;
            }
            return errors;
        }
    }
}
