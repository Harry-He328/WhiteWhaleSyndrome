using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace WhiteWhale.Encounters
{
    /// <summary>Scene wiring: when this piece reports <see cref="when"/>, run <see cref="command"/> on <see cref="target"/>.</summary>
    [Serializable]
    public sealed class PieceLink
    {
        [Tooltip("这块积木发生的事。")] public string when;
        [Tooltip("接着让哪块积木做事。留空表示这块积木自己。")] public FlowPiece target;
        [Tooltip("要执行的指令。")] public string command;
    }

    /// <summary>What a piece offers to flows and scene wiring. Filled once per piece by <see cref="FlowPiece.Define"/>.</summary>
    public sealed class PieceDefinition
    {
        internal readonly List<(string name, Action run)> commands = new List<(string, Action)>();
        internal readonly List<string> events = new List<string>();
        internal readonly List<(string name, Func<bool> check)> conditions = new List<(string, Func<bool>)>();
        public void Command(string name, Action run) => commands.Add((name, run));
        /// <summary>Something that happens at a moment. Waits pass once it has happened since the encounter appeared.</summary>
        public void Event(string name) => events.Add(name);
        /// <summary>A state that is true or false right now, e.g. "船在区内". Waits pass while it is true.</summary>
        public void Condition(string name, Func<bool> check) => conditions.Add((name, check));
    }

    /// <summary>
    /// A gameplay building block inside an encounter. Programmers implement behaviour and declare
    /// commands and events in plain words; designers tune fields, wire events to commands and
    /// drive pieces from the event flow by name.
    /// </summary>
    public abstract class FlowPiece : MonoBehaviour
    {
        [SerializeField, Tooltip("流程里用这个名字找到积木。同名积木会一起执行指令，任意一块发生的事都算。")]
        private string pieceName;
        [SerializeField, Tooltip("这块积木发生某事时，接着让另一块积木执行指令。")]
        private List<PieceLink> links = new List<PieceLink>();

        private PieceDefinition definition;
        private readonly HashSet<string> happened = new HashSet<string>();
        private int depth;

        public string PieceName => string.IsNullOrWhiteSpace(pieceName) ? gameObject.name : pieceName.Trim();
        /// <summary>Kind shown to designers, e.g. "计数器".</summary>
        public abstract string KindLabel { get; }
        public IReadOnlyList<string> Commands => Definition.commands.Select(command => command.name).ToArray();
        public IReadOnlyList<string> Events => Definition.events;
        public IReadOnlyList<string> Conditions => Definition.conditions.Select(condition => condition.name).ToArray();
        /// <summary>Everything a flow can wait for: events and states.</summary>
        public IEnumerable<string> Awaitable => Events.Concat(Conditions);
        public IReadOnlyList<PieceLink> Links => links;
        public event Action<FlowPiece, string> Happened;

        private PieceDefinition Definition
        {
            get
            {
                if (definition != null) return definition;
                definition = new PieceDefinition();
                Define(definition);
                return definition;
            }
        }

        /// <summary>Declare commands and events. Must not change scene state; editors read it from prefabs.</summary>
        protected abstract void Define(PieceDefinition piece);

        public Encounter Owner => GetComponentInParent<Encounter>(true);
        protected Transform Ship => Owner != null && Owner.Ship != null ? Owner.Ship : Encounter.FindShip();

        /// <summary>True once <paramref name="name"/> happened since this piece appeared.</summary>
        public bool HasHappened(string name) => happened.Contains(name);

        /// <summary>For waits: the event has happened, or the state holds right now.</summary>
        public bool IsTrue(string name)
        {
            if (HasHappened(name)) return true;
            var condition = Definition.conditions.FirstOrDefault(candidate => candidate.name == name);
            return condition.check != null && condition.check();
        }

        public bool Execute(string command)
        {
            var entry = Definition.commands.FirstOrDefault(candidate => candidate.name == command);
            if (entry.run == null) return false;
            entry.run();
            return true;
        }

        protected void Emit(string name)
        {
            if (depth > 8)
            {
                Debug.LogWarning(PieceName + "：连线互相触发次数过多，已停止。", this);
                return;
            }
            happened.Add(name);
            depth++;
            try
            {
                Happened?.Invoke(this, name);
                foreach (var link in links)
                {
                    if (link == null || link.when != name) continue;
                    var target = link.target != null ? link.target : this;
                    if (!target.Execute(link.command))
                        Debug.LogWarning(PieceName + "：「" + target.PieceName + "」没有指令「" + link.command + "」。", this);
                }
            }
            finally { depth--; }
        }

        public static IEnumerable<FlowPiece> In(GameObject root) =>
            root != null ? root.GetComponentsInChildren<FlowPiece>(true) : Enumerable.Empty<FlowPiece>();

        public static IEnumerable<FlowPiece> Named(GameObject root, string name) =>
            In(root).Where(piece => piece.PieceName == name);
    }
}
