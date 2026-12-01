using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhiteWhale.Encounters;
using UnityEngine.SceneManagement;
using WhiteWhale.Flow;
using WhiteWhale.Dialogue;

namespace WhiteWhale.FlowStudio
{
    internal sealed class SceneFlowActions : IFlowActions
    {
        private readonly FlowActionContext context;
        private readonly FlowProgress progress;
        private readonly Func<string, UnityEngine.Object> resolveAsset;
        private readonly Dictionary<string, GameObject> bindings;
        private readonly List<GameObject> generated = new List<GameObject>();
        private readonly Dictionary<GameObject, Action> restore = new Dictionary<GameObject, Action>();
        private readonly List<FlowActionRun> actions = new List<FlowActionRun>();
        private readonly List<Encounter> encounters = new List<Encounter>();
        private FlowActionRun currentAction;
        private Vector3 previousPosition;
        private float traveled;
        private bool? wasInside;
        private bool confirmed;
        private string choice;
        private DialogueRun dialogue;
        private readonly List<DialogueRun> dialogues = new List<DialogueRun>();

        public SceneFlowActions(FlowActionContext context, Func<string, UnityEngine.Object> resolveAsset,
            Dictionary<string, GameObject> bindings, FlowProgress progress)
        {
            this.context = context;
            this.progress = progress;
            this.resolveAsset = resolveAsset;
            this.bindings = bindings;
        }

        public void ValidateBindings(FlowDocument document)
        {
            foreach (var node in document.nodes)
                foreach (string reference in node.parameters.ObjectReferences(node.type))
                    if (!string.IsNullOrEmpty(reference) && !NodeParameters.IsContext(reference) && !NodeParameters.IsActionOutput(reference) &&
                        !NodeParameters.IsSpawnOutput(reference) && !NodeParameters.IsSpeakerOutput(reference))
                        Require(bindings.TryGetValue(reference, out var target) && target != null, node,
                            reference == NodeParameters.PlayerShip ? "当前场景未配置玩家船。" : "场景对象未绑定：" + reference);
        }

        public void Confirm() => confirmed = true;
        public IFlowActions Fork() => new SceneFlowActions(context, resolveAsset, bindings, progress);
        public bool RoomCompleted(string key) => progress.Room.GetValueOrDefault(key);
        public GameObject Lookup(string reference, Dictionary<string, GameObject> spawned) => ObjectByReference(reference, spawned);
        public GameObject CapturePoint(Vector3 point)
        {
            var marker = new GameObject("交互发生位置") { hideFlags = HideFlags.HideInHierarchy };
            SceneManager.MoveGameObjectToScene(marker, context.Scene);
            marker.transform.position = point;
            generated.Add(marker);
            return marker;
        }
        public void Choose(string option) => choice = option;

        public bool MatchesObject(string reference, GameObject item, Dictionary<string, GameObject> spawned) =>
            item != null && ObjectByReference(reference, spawned) == item;

        private GameObject ObjectByReference(string reference, Dictionary<string, GameObject> spawned) =>
            NodeParameters.IsSpeakerOutput(reference) ? SpeakerPoint.Find(spawned.GetValueOrDefault(NodeParameters.SpeakerNodeId(reference)),
                NodeParameters.SpeakerName(reference))?.gameObject :
            NodeParameters.IsSpawnOutput(reference) ? spawned.GetValueOrDefault(NodeParameters.SpawnNodeId(reference)) :
            NodeParameters.IsContext(reference) || NodeParameters.IsActionOutput(reference) ? spawned.GetValueOrDefault(reference) : bindings.GetValueOrDefault(reference ?? "");

        private Transform Resolve(StudioNode node, string reference, Dictionary<string, GameObject> spawned)
        {
            GameObject result = ObjectByReference(reference, spawned);
            Require(result != null, node, reference == NodeParameters.PlayerShip ?
                "当前场景中找不到玩家船。" : "找不到对象：" + reference);
            return result.transform;
        }

        private static Transform Point(StudioNode node, Transform owner, string id)
        {
            Transform point = FlowAnchor.Find(owner, id);
            Require(point != null, node, "所选定位点不存在或编号重复。");
            return point;
        }

        private void Spawn(StudioNode node, Dictionary<string, GameObject> spawned)
        {
            var p = node.parameters;
            string roomKey = node.authoringType == "give_room_item" ? node.id : p.progressKey;
            if (p.keepAcrossRetry && progress.RoomObjects.TryGetValue(roomKey, out var existing))
            {
                spawned[node.id] = existing;
                return;
            }
            var prefab = resolveAsset(p.prefabGuid) as GameObject;
            Require(prefab != null, node, "预制体不可用。");
            Transform anchor = Point(node, Resolve(node, p.destination, spawned), p.destinationPoint);
            Vector3 position = anchor.position;
            Quaternion rotation = anchor.rotation * Quaternion.Euler(p.destinationAngles);
            if (p.placement == "relative") position += anchor.rotation * p.placementOffset;
            if (p.placement == "projected")
            {
                Transform reference = Resolve(node, p.orientation, spawned);
                Vector3 forward = Vector3.ProjectOnPlane(reference.forward, Vector3.up).normalized;
                Require(forward.sqrMagnitude > 0, node, "朝向参考没有有效的水平朝向。");
                Vector3 right = Vector3.Cross(Vector3.up, forward);
                float height = (anchor.position + anchor.rotation * p.projectedAnchorOffset).y;
                position = new Vector3(reference.position.x, height, reference.position.z) +
                    right * p.placementOffset.x + Vector3.up * p.placementOffset.y + forward * p.placementOffset.z;
                rotation = prefab.transform.rotation;
            }
            var instance = UnityEngine.Object.Instantiate(prefab, position, rotation);
            if (p.keepAcrossRetry) progress.RoomObjects.Add(roomKey, instance);
            else if (p.keepUntilRetry) progress.ChallengeObjects.Add(instance);
            else generated.Add(instance);
            SceneManager.MoveGameObjectToScene(instance, anchor.gameObject.scene);
            instance.transform.localScale *= p.spawnScale;
            if (string.IsNullOrEmpty(p.sourcePoint))
                instance.transform.position -= rotation * p.spawnOriginOffset * p.spawnScale;
            else
                instance.transform.position += position - Point(node, instance.transform, p.sourcePoint).position;
            if (p.parentToTargetRoot) instance.transform.SetParent(anchor.root, true);
            instance.SetActive(true);
            spawned[node.id] = instance;
            FlowSceneChanges.Notify(instance.scene);
        }

        private void Move(StudioNode node, Transform item, Transform target)
        {
            Require(item != target && !target.IsChildOf(item), node, "不能移动到自身或子对象。");
            Scene previous = item.gameObject.scene;
            if (!generated.Contains(item.gameObject) && !restore.ContainsKey(item.gameObject))
            {
                Transform parent = item.parent;
                Vector3 position = item.localPosition;
                Quaternion rotation = item.localRotation;
                Vector3 scale = item.localScale;
                restore.Add(item.gameObject, () =>
                {
                    if (item == null || !previous.isLoaded) return;
                    Scene current = item.gameObject.scene;
                    item.SetParent(null, true);
                    if (current != previous) SceneManager.MoveGameObjectToScene(item.gameObject, previous);
                    item.SetParent(parent, false);
                    item.SetLocalPositionAndRotation(position, rotation);
                    item.localScale = scale;
                    FlowSceneChanges.Notify(current);
                    if (current != previous) FlowSceneChanges.Notify(previous);
                });
            }
            Scene destination = target.gameObject.scene;
            if (destination != previous)
            {
                item.SetParent(null, true);
                SceneManager.MoveGameObjectToScene(item.gameObject, destination);
            }
            var p = node.parameters;
            Vector3 positionAtTarget = target.position + (p.customLocation ? target.rotation * p.placementOffset : Vector3.zero);
            item.SetPositionAndRotation(positionAtTarget, target.rotation * Quaternion.Euler(p.destinationAngles));
            FlowSceneChanges.Notify(previous);
            if (destination != previous) FlowSceneChanges.Notify(destination);
        }

        public void Enter(StudioNode node, Dictionary<string, GameObject> spawned)
        {
            var p = node.parameters;
            switch (node.type)
            {
                case NodeCatalog.EncounterAppear: Appear(node, spawned); break;
                case NodeCatalog.PieceCommand:
                    foreach (var piece in Pieces(node, spawned))
                        Require(piece.Execute(p.pieceAction), node, "「" + p.piece + "」没有指令「" + p.pieceAction + "」。");
                    break;
                case NodeCatalog.WaitPiece: Pieces(node, spawned); break;
                case "wait_travel":
                    previousPosition = Resolve(node, p.subject, spawned).position;
                    traveled = 0;
                    break;
                case "wait_confirmation": confirmed = false; break;
                case "wait_region": wasInside = null; break;
                case "feedback": context.Feedback?.Invoke(p.note, p.seconds); break;
                case "choice": choice = null; break;
                case NodeCatalog.Dialogue:
                    GameObject speaker = p.narration ? null : Resolve(node, p.Speaker, spawned).gameObject;
                    dialogue = DialogueView.Ensure(context.Scene).Show(speaker,
                        (p.lines ?? new List<DialogueLine>()).Select(l => l?.text ?? "").ToArray(),
                        (p.choices ?? new List<DialogueChoice>()).Select(c => c?.text?.Trim() ?? "").ToArray());
                    dialogues.Add(dialogue);
                    break;
                case "set_flag":
                    if (p.HasNamedProgress) progress.Records(p)[p.progressKey] = p.value;
                    break;
                case "spawn": Spawn(node, spawned); break;
                case "transfer":
                    Move(node, Resolve(node, p.item, spawned), Point(node, Resolve(node, p.destination, spawned), p.destinationPoint));
                    break;
                case "run_action":
                    var action = resolveAsset(p.actionGuid) as FlowAction;
                    Require(action != null, node, "动作资源不可用。");
                    var subject = string.IsNullOrEmpty(action.SubjectLabel) ? null : Resolve(node, p.item, spawned).gameObject;
                    var target = string.IsNullOrEmpty(action.TargetLabel) ? null : Resolve(node, p.destination, spawned).gameObject;
                    Require(subject == null || action.AcceptsSubject(subject), node, "对象不符合动作要求。");
                    Require(target == null || action.AcceptsTarget(target), node, "目标不符合动作要求。");
                    var inputs = new Dictionary<string, GameObject>();
                    foreach (var key in action.AdditionalInputs)
                    {
                        var input = p.actionInputs?.Find(i => i?.name == key);
                        inputs[key] = Resolve(node, input?.reference, spawned).gameObject;
                    }
                    currentAction = action.Begin(context, subject, target, inputs);
                    Require(currentAction != null, node, "动作没有返回执行结果。");
                    actions.Add(currentAction);
                    break;
            }
        }

        public string Poll(StudioNode node, float elapsed, Dictionary<string, GameObject> spawned)
        {
            var p = node.parameters;
            switch (node.type)
            {
                case "wait_travel":
                    Vector3 position = Resolve(node, p.subject, spawned).position;
                    Vector3 step = position - previousPosition;
                    if (p.planarDistance) step.y = 0;
                    traveled += step.magnitude;
                    previousPosition = position;
                    return traveled >= p.travelDistance ? "next" : null;
                case "wait_near":
                    return InRange(Resolve(node, p.subject, spawned), Resolve(node, p.target, spawned).position, p) ? "next" : null;
                case "wait_region":
                    var center = Point(node, Resolve(node, p.target, spawned), p.destinationPoint);
                    var ship = Resolve(node, p.subject, spawned);
                    bool inside;
                    if (p.placeRadius)
                    {
                        var regionCenter = center.position + (p.customLocation ? center.rotation * p.placementOffset : Vector3.zero);
                        inside = InRange(ship, regionCenter, p);
                    }
                    else
                    {
                        var region = center.GetComponent<FlowRegion>();
                        Require(region != null, node, "所选对象上没有对应的区域。");
                        inside = region.Contains(ship.position);
                    }
                    bool reached = inside && (!p.requireEntry || wasInside == false);
                    wasInside = inside;
                    return reached ? "next" : null;
                case NodeCatalog.WaitPiece:
                    return Pieces(node, spawned).Any(piece => piece.IsTrue(p.pieceAction)) ? "next" : null;
                case "wait_confirmation": return confirmed ? "next" : null;
                case "choice": return choice;
                case NodeCatalog.Dialogue:
                    if (dialogue == null || !dialogue.Finished) return null;
                    dialogues.Remove(dialogue);
                    string port = dialogue.Choice >= 0 && p.choices != null && dialogue.Choice < p.choices.Count
                        ? p.choices[dialogue.Choice].id : "next";
                    dialogue = null;
                    return port;
                case "delay": return elapsed >= p.seconds ? "next" : null;
                case "branch": case "wait_condition":
                    bool satisfied = p.conditionKind switch
                    {
                        "distance" => InRange(Resolve(node, p.subject, spawned), Resolve(node, p.target, spawned).position, p),
                        "label" => LabelSystem.HasLabel(Resolve(node, p.target, spawned).GetComponent<Item>(), p.requiredLabel),
                        "progress" => progress.Records(p).GetValueOrDefault(p.progressKey) == p.value,
                        _ => throw new InvalidOperationException("未配置条件。")
                    };
                    if (node.type == "wait_condition") return satisfied ? "next" : null;
                    return satisfied ? "yes" : "no";
                case "run_action":
                    string result = currentAction.PollResult();
                    if (result != null && currentAction.ResultObject != null)
                        spawned[NodeParameters.ActionOutputPrefix + node.id] = currentAction.ResultObject;
                    return result;
                default: return "next";
            }
        }

        private static bool InRange(Transform actor, Vector3 center, NodeParameters parameters)
        {
            Vector3 distance = actor.position - center;
            if (parameters.planarDistance) distance.y = 0;
            return distance.sqrMagnitude <= parameters.radius * parameters.radius;
        }

        private void Appear(StudioNode node, Dictionary<string, GameObject> spawned)
        {
            var p = node.parameters;
            var prefab = resolveAsset(p.prefabGuid) as GameObject;
            Require(prefab != null && prefab.GetComponent<Encounter>() != null, node, "遭遇预制体不可用。");
            
            
            //这里的无效内容逻辑有点多
            
            Transform ship = Resolve(node, NodeParameters.PlayerShip, spawned);
            Vector3 forward = Vector3.ProjectOnPlane(ship.forward, Vector3.up);
            Require(forward.sqrMagnitude > 1e-6f, node, "玩家船没有有效的水平朝向。");
            forward.Normalize();
            OceanSurface ocean = ship.gameObject.scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<OceanSurface>(true)).FirstOrDefault();
            Vector3 waterPoint = ship.position + forward * p.aheadDistance;
            if (ocean != null) waterPoint.y = ocean.transform.position.y;
            var instance = UnityEngine.Object.Instantiate(prefab, waterPoint, Quaternion.LookRotation(-forward));
            SceneManager.MoveGameObjectToScene(instance, ship.gameObject.scene);
            if (ocean != null) instance.transform.SetParent(ocean.transform.root, true);
            var encounter = instance.GetComponent<Encounter>();
            instance.transform.position += encounter.WaterlineOffset;
            encounter.Bind(ship);
            encounters.Add(encounter);
            spawned[node.id] = instance;
            spawned[NodeParameters.EncounterInstance] = instance;
            FlowSceneChanges.Notify(instance.scene);
        }

        private FlowPiece[] Pieces(StudioNode node, Dictionary<string, GameObject> spawned)
        {
            var instance = spawned.GetValueOrDefault(NodeParameters.EncounterInstance);
            Require(instance != null, node, "遭遇尚未出现。");
            var pieces = FlowPiece.Named(instance, node.parameters.piece).ToArray();
            Require(pieces.Length != 0, node, "遭遇里没有名为「" + node.parameters.piece + "」的积木。");
            return pieces;
        }

        public bool EncounterIgnored(GameObject encounter) => encounter != null && encounter.GetComponent<Encounter>()?.Ignored == true;

        public void DisposeEncounter(GameObject instance)
        {
            // The event replays from its start: whatever this run was saying is cut off.
            foreach (var run in dialogues) run.Cancel();
            dialogues.Clear();
            dialogue = null;
            if (instance == null) return;
            encounters.Remove(instance.GetComponent<Encounter>());
            var scene = instance.scene;
            instance.SetActive(false);
            FlowSceneChanges.Removing(instance);
            UnityEngine.Object.Destroy(instance);
            FlowSceneChanges.Notify(scene);
        }

        /// <summary>The event finished: the encounter stays until the ship leaves it, or until the challenge restarts.</summary>
        public void EventEnded(Dictionary<string, GameObject> spawned)
        {
            var instance = spawned.GetValueOrDefault(NodeParameters.EncounterInstance);
            var encounter = instance != null ? instance.GetComponent<Encounter>() : null;
            if (encounter == null) return;
            encounter.Finish();
            encounters.Remove(encounter);
            progress.ChallengeObjects.Add(instance);
        }

        public void Stop()
        {
            foreach (var encounter in encounters.ToArray()) if (encounter != null) DisposeEncounter(encounter.gameObject);
            encounters.Clear();
            for (int i = actions.Count - 1; i >= 0; i--) actions[i].Stop();
            actions.Clear();
            currentAction = null;
            foreach (var run in dialogues) run.Cancel();
            dialogues.Clear();
            dialogue = null;
            foreach (var apply in restore.Values) apply();
            restore.Clear();
            foreach (var retained in System.Linq.Enumerable.Concat(progress.RoomObjects.Values, progress.ChallengeObjects))
                if (retained != null && generated.Exists(parent => parent != null && retained.transform.IsChildOf(parent.transform)))
                    retained.transform.SetParent(null, true);
            foreach (var instance in generated)
            {
                if (instance == null) continue;
                var scene = instance.scene;
                instance.SetActive(false);
                FlowSceneChanges.Removing(instance);
                UnityEngine.Object.Destroy(instance);
                FlowSceneChanges.Notify(scene);
            }
            generated.Clear();
        }

        private static void Require(bool condition, StudioNode node, string message)
        {
            if (!condition) throw new InvalidOperationException(node.Name + "：" + message);
        }
    }
}
