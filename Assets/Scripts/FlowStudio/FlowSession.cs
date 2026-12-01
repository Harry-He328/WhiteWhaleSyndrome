using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace WhiteWhale.FlowStudio
{
    /// <summary>Game integrations implement this boundary; the editor uses SimulationActions.</summary>
    public interface IFlowActions
    {
        void Enter(StudioNode node, Dictionary<string, GameObject> spawned);
        // null = waiting, otherwise an output port ID. Throw to report an execution error.
        string Poll(StudioNode node, float elapsed, Dictionary<string, GameObject> spawned);
        bool MatchesObject(string reference, GameObject item, Dictionary<string, GameObject> spawned) => true;
        IFlowActions Fork();
        bool RoomCompleted(string key);
        GameObject Lookup(string reference, Dictionary<string, GameObject> spawned) => spawned.GetValueOrDefault(reference);
        GameObject CapturePoint(Vector3 point) => null;
        // Encounter lifecycle. The session owns restart; implementations own the scene object.
        bool EncounterIgnored(GameObject encounter) => false;
        void DisposeEncounter(GameObject encounter) { }
        void EventEnded(Dictionary<string, GameObject> spawned) { }
        void Stop();
    }

    public enum SessionStatus { Running, Completed, Failed, Stopped }

    public sealed class FlowProgress
    {
        public readonly Dictionary<string, bool> Room = new Dictionary<string, bool>();
        public readonly Dictionary<string, bool> Challenge = new Dictionary<string, bool>();
        public readonly Dictionary<string, GameObject> RoomObjects = new Dictionary<string, GameObject>();
        public readonly List<GameObject> ChallengeObjects = new List<GameObject>();
        public Dictionary<string, bool> Records(NodeParameters p) => p.progressScope == "room" ? Room : Challenge;
        public void ResetChallenge()
        {
            Challenge.Clear();
            foreach (var retained in RoomObjects.Values)
                if (retained != null && ChallengeObjects.Exists(parent => parent != null && retained.transform.IsChildOf(parent.transform)))
                    retained.transform.SetParent(null, true);
            foreach (var instance in ChallengeObjects)
            {
                if (instance == null) continue;
                instance.SetActive(false);
                FlowSceneChanges.Removing(instance);
                UnityEngine.Object.Destroy(instance);
            }
            ChallengeObjects.Clear();
        }
    }

    /// <summary>Executes a snapshot of the graph and its referenced events.</summary>
    public sealed class FlowSession
    {
        private sealed class Frame
        {
            public FlowDocument document;
            public StudioNode node;
            public float elapsed;
            public bool entered;
            public bool receivedSignal;
            public readonly Dictionary<string, bool> records = new Dictionary<string, bool>();
            public bool hasEncounter;
            public readonly Dictionary<string, GameObject> spawned = new Dictionary<string, GameObject>();
            public readonly List<FlowSession> responses = new List<FlowSession>();
            public readonly Dictionary<string, string> simulatedInputs = new Dictionary<string, string>();
        }
        private readonly List<Frame> stack = new List<Frame>();
        private readonly Dictionary<string, FlowDocument> events = new Dictionary<string, FlowDocument>();
        private readonly IFlowActions actions;
        private FlowSession signalRoot;
        public SessionStatus Status { get; private set; } = SessionStatus.Running;
        public string ExecutionError { get; private set; }
        public string Message { get; private set; } = "流程已开始";
        public List<string> Log { get; } = new List<string>();
        public HashSet<string> Completed { get; } = new HashSet<string>();
        private Frame Current => stack.Count == 0 ? null : stack[stack.Count - 1];
        public FlowDocument CurrentDocument => Current?.document;
        public StudioNode CurrentNode => Current?.node;
        public bool EncounterActive => stack.Any(frame => frame.hasEncounter);
        public string Breadcrumb => string.Join(" / ", stack.Select(f => f.document.title));
        public event Action Changed;
        public IFlowActions Actions => actions;
        public IEnumerable<FlowSession> RunningSessions()
        {
            yield return this;
            foreach (var child in stack.SelectMany(f => f.responses).Where(s => s.Status == SessionStatus.Running))
                foreach (var session in child.RunningSessions()) yield return session;
        }

        public bool ReceiveSignal(string name, GameObject subject = null, GameObject target = null, GameObject actor = null, Vector3? position = null,
            string simulatedItem = null, string simulatedTarget = null, string progressKey = null)
        {
            var frame = Current;
            if (Status != SessionStatus.Running || frame == null || string.IsNullOrWhiteSpace(name)) return false;
            bool Match(string key, GameObject actual, string simulated, Frame owner) => string.IsNullOrEmpty(key) ||
                (actions is SimulationActions ? (owner.simulatedInputs.GetValueOrDefault(key) ?? key) == simulated :
                    actions.MatchesObject(key, actual, owner.spawned));
            bool Matches(StudioNode node, Frame owner) => node.parameters.signal == name &&
                (name != FlowSignals.RoomCompleted || node.parameters.progressKey == progressKey) &&
                Match(node.parameters.item, subject, simulatedItem, owner) && Match(node.parameters.target, target, simulatedTarget, owner);
            void Bind(Frame receiver, IFlowActions handler)
            {
                receiver.spawned[NodeParameters.SignalObject] = subject;
                receiver.spawned[NodeParameters.SignalTarget] = target;
                receiver.spawned[NodeParameters.SignalActor] = actor;
                receiver.spawned[NodeParameters.SignalPoint] = position.HasValue ? handler.CapturePoint(position.Value) : null;
                receiver.simulatedInputs[NodeParameters.SignalObject] = simulatedItem;
                receiver.simulatedInputs[NodeParameters.SignalTarget] = simulatedTarget;
            }
            bool accepted = false;
            foreach (var owner in stack)
            {
                foreach (var child in owner.responses.ToArray())
                    accepted |= child.ReceiveSignal(name, subject, target, actor, position, simulatedItem, simulatedTarget, progressKey);
                foreach (var rule in owner.document.nodes.Where(n => n.type == "on_signal" && n.parameters.executableTrigger && Matches(n, owner)))
                {
                    var childDoc = events[FlowFileStore.FileName(rule.parameters.eventFile)];
                    var child = new FlowSession(childDoc, file => events[FlowFileStore.FileName(file)], actions.Fork());
                    child.signalRoot = signalRoot ?? this;
                    Bind(child.Current, child.actions);
                    if (!string.IsNullOrEmpty(rule.parameters.destination))
                        child.Current.spawned[NodeParameters.MappedPoint] = actions.Lookup(rule.parameters.destination, owner.spawned);
                    owner.responses.Add(child);
                    Log.Add(FlowSignals.Label(name) + " → " + childDoc.title);
                    accepted = true;
                }
            }
            if (frame.entered && !frame.receivedSignal && frame.node.type == "wait_signal" && Matches(frame.node, frame))
            {
                Bind(frame, actions);
                frame.receivedSignal = accepted = true;
            }
            if (accepted || actions is SimulationActions) Log.Add((accepted ? "已响应 " : "未匹配 ") + (FlowSignals.Label(name) ?? name) + " · " +
                (simulatedItem ?? (subject == null ? "—" : subject.name)) + " → " + (simulatedTarget ?? (target == null ? "—" : target.name)));
            return accepted;
        }

        public FlowSession(FlowDocument root, Func<string, FlowDocument> load, IFlowActions actions)
        {
            this.actions = actions;
            FlowDocument CachedLoad(string name)
            {
                string key = FlowFileStore.FileName(name);
                if (!events.TryGetValue(key, out FlowDocument doc))
                {
                    doc = load(key).Clone();
                    events[key] = doc;
                }
                return doc;
            }
            root = root.Clone();
            List<string> errors = FlowValidation.Check(root, CachedLoad);
            if (errors.Count > 0) { Fail(string.Join("\n", errors)); return; }
            var frame = new Frame { document = root, node = root.Find(root.entry) };
            stack.Add(frame);
        }

        public void Advance(float deltaTime, int transitionBudget = 128)
        {
            if (Status != SessionStatus.Running || Current == null) return;
            Current.elapsed += Math.Max(0, deltaTime);
            try
            {
                for (int index = 0; index < stack.Count; index++)
                    if (stack[index].hasEncounter && actions.EncounterIgnored(EncounterOf(stack[index])))
                    {
                        RefreshEncounter(index);
                        break;
                    }
                foreach (var owner in stack)
                    foreach (var child in owner.responses.ToArray())
                    {
                        child.Advance(deltaTime);
                        if (child.ExecutionError != null) throw new InvalidOperationException(child.ExecutionError);
                        if (child.Status == SessionStatus.Running) continue;
                        Log.Add(child.CurrentDocument.title + " · " + child.Message);
                        child.Stop();
                        owner.responses.Remove(child);
                    }
                for (int i = 0; i < transitionBudget; i++)
                {
                    Frame frame = Current;
                    StudioNode node = frame.node;
                    if (!frame.entered)
                    {
                        frame.entered = true;
                        Log.Add(frame.document.title + " › " + node.Name);
                        bool newlySolved = node.type == "set_flag" && node.parameters.progressScope == "room" &&
                            node.parameters.value && !actions.RoomCompleted(node.parameters.progressKey);
                        actions.Enter(node, frame.spawned);
                        if (node.type == NodeCatalog.EncounterAppear) frame.hasEncounter = true;
                        if (newlySolved) (signalRoot ?? this).ReceiveSignal(FlowSignals.RoomCompleted, progressKey: node.parameters.progressKey);
                        if (node.type == "set_flag")
                        {
                            frame.records[NodeParameters.ConditionOutput(node.id)] = node.parameters.value;
                            if (!string.IsNullOrEmpty(node.parameters.flag)) frame.records[node.parameters.flag] = node.parameters.value;
                        }
                        Message = node.Name;
                        Changed?.Invoke();
                    }
                    if (node.type == "end")
                    {
                        foreach (var response in frame.responses) response.Stop();
                        frame.responses.Clear();
                        if (frame.hasEncounter) actions.EventEnded(frame.spawned);
                        frame.hasEncounter = false;
                        Completed.Add(frame.document.id + "/" + node.id);
                        if (stack.Count == 1)
                        {
                            Status = node.parameters.success ? SessionStatus.Completed : SessionStatus.Failed;
                            Message = node.parameters.success ? "流程完成" : "流程失败";
                            Log.Add(Message); Changed?.Invoke(); return;
                        }
                        stack.RemoveAt(stack.Count - 1);
                        Move(NodeCatalog.EndPort(node));
                        continue;
                    }
                    if (node.type == "call_event")
                    {
                        FlowDocument child = events[FlowFileStore.FileName(node.parameters.eventFile)];
                        var childFrame = new Frame { document = child, node = child.Find(child.entry) };
                        foreach (var input in frame.simulatedInputs) childFrame.simulatedInputs[input.Key] = input.Value;
                        foreach (var role in FlowSignals.Roles)
                            if (frame.spawned.TryGetValue(role.key, out var inherited)) childFrame.spawned[role.key] = inherited;
                        if (!string.IsNullOrEmpty(node.parameters.item))
                            childFrame.spawned[NodeParameters.SignalObject] = actions.Lookup(node.parameters.item, frame.spawned);
                        if (!string.IsNullOrEmpty(node.parameters.target))
                            childFrame.spawned[NodeParameters.SignalTarget] = actions.Lookup(node.parameters.target, frame.spawned);
                        if (!string.IsNullOrEmpty(node.parameters.destination))
                            childFrame.spawned[NodeParameters.MappedPoint] = actions.Lookup(node.parameters.destination, frame.spawned);
                        if (!string.IsNullOrEmpty(node.parameters.item))
                            childFrame.simulatedInputs[NodeParameters.SignalObject] = frame.simulatedInputs.GetValueOrDefault(node.parameters.item) ?? node.parameters.item;
                        if (!string.IsNullOrEmpty(node.parameters.target))
                            childFrame.simulatedInputs[NodeParameters.SignalTarget] = frame.simulatedInputs.GetValueOrDefault(node.parameters.target) ?? node.parameters.target;
                        stack.Add(childFrame);
                        Changed?.Invoke(); continue;
                    }
                    string port;
                    if ((node.type == "branch" || node.type == "wait_condition") && node.parameters.conditionKind == "recorded")
                    {
                        bool recorded = frame.records.GetValueOrDefault(node.parameters.flag);
                        port = node.type == "branch" ? (recorded ? "yes" : "no") : (recorded ? "next" : null);
                    }
                    else port = node.type == "wait_signal" ? (frame.receivedSignal ? "next" : null) :
                        node.type == "start" ? "next" : actions.Poll(node, frame.elapsed, frame.spawned);
                    if (port == null) return;
                    Move(port);
                }
                // A bounded call deliberately supports single-stepping; unfinished work resumes next frame.
            }
            catch (Exception exception) { Fail(exception.Message); }
        }
        private void Move(string port)
        {
            Frame frame = Current;
            StudioEdge edge = frame.document.Output(frame.node.id, port);
            if (edge == null) throw new InvalidOperationException(frame.node.Name + "：未设置下一步。");
            Completed.Add(frame.document.id + "/" + frame.node.id);
            frame.node = frame.document.Find(edge.to) ?? throw new InvalidOperationException("目标节点不存在。");
            frame.elapsed = 0; frame.entered = false; frame.receivedSignal = false;
            Changed?.Invoke();
        }
        private GameObject EncounterOf(Frame frame) => frame.spawned.GetValueOrDefault(NodeParameters.EncounterInstance);

        /// <summary>The player left an encounter without engaging: put it away and replay its event from the start.</summary>
        public void RefreshEncounter()
        {
            int index = stack.FindIndex(frame => frame.hasEncounter);
            if (Status == SessionStatus.Running && index >= 0) { RefreshEncounter(index); Advance(0); }
        }

        private void RefreshEncounter(int index)
        {
            for (int i = stack.Count - 1; i > index; i--)
            {
                foreach (var response in stack[i].responses) response.Stop();
                stack.RemoveAt(i);
            }
            var frame = stack[index];
            foreach (var response in frame.responses) response.Stop();
            frame.responses.Clear();
            actions.DisposeEncounter(EncounterOf(frame));
            // Keep context handed in by the caller (signal object, mapped point); drop everything this run produced.
            foreach (string key in frame.spawned.Keys.Where(key => !NodeParameters.IsContext(key)).ToArray()) frame.spawned.Remove(key);
            frame.records.Clear();
            frame.hasEncounter = false;
            frame.node = frame.document.Find(frame.document.entry);
            frame.elapsed = 0; frame.entered = false; frame.receivedSignal = false;
            Log.Add(frame.document.title + " · 玩家驶远，遭遇重新出现");
            Changed?.Invoke();
        }

        private void Fail(string message)
        { ExecutionError = message; Status = SessionStatus.Failed; Message = message; Log.Add("错误：" + message); Changed?.Invoke(); }
        public void Stop()
        {
            foreach (var child in stack.SelectMany(f => f.responses)) child.Stop();
            actions.Stop(); Status = SessionStatus.Stopped; Message = "流程已停止"; Changed?.Invoke();
        }
    }

    /// <summary>No scene objects are touched. UI buttons supply otherwise external conditions.</summary>
    public sealed class SimulationActions : IFlowActions
    {
        private readonly FlowProgress progress;
        public SimulationActions() : this(new FlowProgress()) { }
        private SimulationActions(FlowProgress progress) => this.progress = progress;
        public IFlowActions Fork() => new SimulationActions(progress);
        public bool RoomCompleted(string key) => progress.Room.GetValueOrDefault(key);
        public readonly List<string> Effects = new List<string>();
        private string outcome;
        public void Resolve(string port) => outcome = port;
        public void Enter(StudioNode node, Dictionary<string, GameObject> spawned)
        {
            outcome = null;
            NodeParameters p = node.parameters;
            switch (node.type)
            {
                case "set_flag":
                    if (p.HasNamedProgress) progress.Records(p)[p.progressKey] = p.value;
                    break;
                case "spawn": Effects.Add("生成：" + node.Name); break;
                case "transfer": Effects.Add("移动：" + node.Name); break;
                case "run_action": Effects.Add("执行：" + node.Name); break;
                case NodeCatalog.EncounterAppear: Effects.Add($"放出遭遇（船前方 {p.aheadDistance:0.##} 米）"); break;
                case NodeCatalog.PieceCommand: Effects.Add(p.piece + " → " + p.pieceAction); break;
                case "feedback": Effects.Add(p.note); break;
            }
        }
        public string Poll(StudioNode node, float elapsed, Dictionary<string, GameObject> spawned)
        {
            if (outcome != null) return outcome;
            switch (node.type)
            {
                case "branch" when node.parameters.conditionKind == "progress":
                case "wait_condition" when node.parameters.conditionKind == "progress":
                    bool matches = progress.Records(node.parameters).GetValueOrDefault(node.parameters.progressKey) == node.parameters.value;
                    if (node.type == "wait_condition") return matches ? "next" : null;
                    return matches ? "yes" : "no";
                case "wait_near": case "wait_region": case "wait_travel": case "wait_confirmation": case "run_action": case "choice":
                case NodeCatalog.Dialogue: return null;
                case "delay": return elapsed >= node.parameters.seconds ? "next" : null;
                case NodeCatalog.WaitPiece: case "wait_condition": case "branch": return null;
                default: return "next";
            }
        }
        public void Stop() { outcome = null; Effects.Clear(); }
    }

    /// <summary>JSON snapshots keep Undo independent of UnityEditor and support a standalone player.</summary>
    public sealed class DocumentHistory
    {
        private readonly List<string> undo = new List<string>();
        private readonly Stack<string> redo = new Stack<string>();
        public bool CanUndo => undo.Count > 0;
        public bool CanRedo => redo.Count > 0;
        public void Record(string before, FlowDocument after)
        {
            if (before == after.ToJson()) return;
            undo.Add(before); if (undo.Count > 80) undo.RemoveAt(0); redo.Clear();
        }
        public FlowDocument Undo(FlowDocument current)
        {
            if (!CanUndo) return current;
            redo.Push(current.ToJson()); string json = undo[undo.Count - 1]; undo.RemoveAt(undo.Count - 1);
            return FlowDocument.FromJson(json);
        }
        public FlowDocument Redo(FlowDocument current)
        {
            if (!CanRedo) return current;
            undo.Add(current.ToJson()); return FlowDocument.FromJson(redo.Pop());
        }
        public void Clear() { undo.Clear(); redo.Clear(); }
    }
}
