using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WhiteWhale.FlowStudio
{
    public abstract class FlowAction : ScriptableObject
    {
        public virtual string DisplayName => name;
        public virtual string Description => "";
        public virtual string SubjectLabel => null;
        public virtual string TargetLabel => null;
        public virtual string[] ResultPorts => new[] { "success", "failure" };
        public virtual IReadOnlyList<string> AdditionalInputs => Array.Empty<string>();
        public virtual string OutputObjectLabel => null;
        public virtual bool AcceptsSubject(GameObject subject) => subject != null;
        public virtual bool AcceptsTarget(GameObject target) => target != null;
        public abstract FlowActionRun Begin(FlowActionContext context, GameObject subject, GameObject target);
        public virtual FlowActionRun Begin(FlowActionContext context, GameObject subject, GameObject target,
            IReadOnlyDictionary<string, GameObject> inputs) => Begin(context, subject, target);
    }

    public abstract class FlowActionRun
    {
        public abstract bool? Poll();
        public virtual string PollResult()
        {
            var result = Poll();
            return result.HasValue ? (result.Value ? "success" : "failure") : null;
        }
        public virtual GameObject ResultObject => null;
        public abstract void Stop();
    }

    public sealed class FlowActionContext
    {
        public GameObject Host { get; }
        public Action<string, float> Feedback { get; }
        public Scene Scene => Host.scene;
        public FlowActionContext(GameObject host, Action<string, float> feedback = null) { Host = host; Feedback = feedback; }
    }
}
