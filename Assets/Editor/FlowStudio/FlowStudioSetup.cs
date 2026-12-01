using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WhiteWhale.FlowStudio;

public static class FlowStudioSetup
{
    public const string ScenePath = "Assets/Scenes/FlowStudio.unity";

    [MenuItem("White Whale/Flow Studio/打开事件编辑器")]
    public static void Open()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene(ScenePath);
        EditorApplication.ExecuteMenuItem("Window/General/Game");
    }

    [MenuItem("White Whale/Flow Studio/运行文件与流程检查")]
    public static void VerifyMenu() => Debug.Log(Verify());

    public static string Verify()
    {
        var report = new List<string>();
        void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException("FAIL " + label);
            report.Add("PASS " + label);
        }

        var project = new FlowFileStore(FlowFileStore.DefaultRoot);
        string startupFile = project.StartupFile ?? throw new InvalidOperationException("未设置游戏入口。");
        var main = project.Load(startupFile);
        var errors = FlowValidation.Check(main, project.Load, project.ResolveAsset);
        Check(errors.Count == 0, "startup flow and referenced events validate: " + string.Join(" / ", errors));

        var root = new FlowFileStore(Path.Combine(Path.GetTempPath(), "WhiteWhaleFlowStudioVerification"));
        foreach (string file in project.List().Where(FlowFileStore.IsEvent))
        {
            var package = project.ReadEvent(file);
            root.Save(file, package.graph);
            Check(root.Load(file).ToJson() == package.graph.ToJson(), "event round trip: " + file);
            var asset = AssetDatabase.LoadAssetAtPath<FlowEventAsset>("Assets/Resources/FlowEvents/" + file);
            var imported = asset?.Assets.Where(reference => reference.asset != null).Select(reference => reference.guid).ToHashSet();
            Check(imported != null && imported.SetEquals(package.AssetGuids()), "event dependencies import: " + file);
        }

        var timed = FlowDocument.Empty("event", "等待");
        var delay = timed.Add("delay", new Vector2(150, 70));
        delay.parameters.seconds = 2;
        timed.Connect(timed.entry, "next", delay.id);
        timed.Connect(delay.id, "next", timed.nodes.Single(node => node.type == "end").id);
        var actions = new SimulationActions();
        var session = new FlowSession(timed, root.Load, actions);
        session.Advance(0);
        timed.Find(delay.id).parameters.seconds = 0;
        session.Advance(1);
        Check(session.Status == SessionStatus.Running, "delay runs with the original snapshot");
        session.Advance(1);
        Check(session.Status == SessionStatus.Completed, "delay completes");
        session.Stop();
        Check(session.Status == SessionStatus.Stopped, "stop clears the session");

        var history = new DocumentHistory();
        string before = timed.ToJson();
        var added = timed.Add("set_flag", new Vector2(120, 240));
        history.Record(before, timed);
        timed = history.Undo(timed);
        Check(timed.Find(added.id) == null, "undo restores document snapshot");
        timed = history.Redo(timed);
        Check(timed.Find(added.id) != null, "redo restores node identity");
        Check(FlowValidation.Check(timed).Count > 0, "unconnected node is reported");

        var voyage = FlowDocument.Empty("main", "航行");
        var holding = voyage.Add("delay", Vector2.zero);
        holding.parameters.seconds = 100;
        voyage.Connect(voyage.entry, "next", holding.id);
        voyage.Connect(holding.id, "next", voyage.nodes.Single(n => n.type == "end").id);
        var trigger = voyage.Add("on_signal", Vector2.zero);
        trigger.parameters.signal = FlowSignals.Damaged;
        trigger.parameters.eventFile = "repair.event";
        var repair = FlowDocument.Empty("event", "修补");
        var use = repair.Add("wait_signal", Vector2.zero);
        use.parameters.signal = FlowSignals.ItemUsed;
        use.parameters.target = NodeParameters.SignalTarget;
        repair.Connect(repair.entry, "next", use.id);
        repair.Connect(use.id, "next", repair.nodes.Single(n => n.type == "end").id);
        var concurrent = new FlowSession(voyage, file => repair, new SimulationActions());
        concurrent.Advance(0);
        concurrent.ReceiveSignal(FlowSignals.Damaged, simulatedTarget: "left");
        concurrent.ReceiveSignal(FlowSignals.Damaged, simulatedTarget: "right");
        concurrent.Advance(0);
        Check(concurrent.RunningSessions().Count() == 3, "two independent repairs while voyage continues");
        Check(!concurrent.ReceiveSignal(FlowSignals.ItemUsed, simulatedTarget: "other"), "unrelated target ignored");
        Check(concurrent.ReceiveSignal(FlowSignals.ItemUsed, simulatedTarget: "right"), "right repair accepted");
        concurrent.Advance(0);
        Check(concurrent.RunningSessions().Count() == 2 && concurrent.CurrentNode.id == holding.id, "left repair and voyage remain active");
        concurrent.ReceiveSignal(FlowSignals.ItemUsed, simulatedTarget: "left");
        concurrent.Advance(0);
        Check(concurrent.RunningSessions().Count() == 1, "both repairs complete independently");
        concurrent.Stop();

        var progress = new FlowProgress();
        progress.Challenge["航次"] = true;
        progress.Room["机关"] = true;
        progress.ResetChallenge();
        Check(progress.Room["机关"] && progress.Challenge.Count == 0, "retry retains room progress only");

        var puzzle = FlowDocument.Empty("event", "机关验证");
        var watch = puzzle.Add("when_room", Vector2.zero);
        watch.parameters.progressKey = "壁柜";
        watch.parameters.eventFile = "opened.event";
        var previous = puzzle.entry;
        foreach (string name in new[] { "抽屉", "壁柜", "壁柜" })
        {
            var solved = puzzle.Add("mark_room", Vector2.zero);
            solved.parameters.progressKey = name;
            puzzle.Connect(previous, "next", solved.id);
            previous = solved.id;
        }
        var sailing = puzzle.Add("sail", Vector2.zero);
        puzzle.Connect(previous, "next", sailing.id);
        puzzle.Connect(sailing.id, "next", puzzle.nodes.Single(n => n.type == "end").id);
        var opened = FlowDocument.Empty("event", "壁柜奖励");
        var rehearsal = new FlowSession(puzzle, file => opened, new SimulationActions());
        rehearsal.Advance(0);
        Check(rehearsal.CurrentNode?.authoringType == "sail" && rehearsal.RunningSessions().Count() == 2,
            "only the named puzzle starts one response despite repeated completion");
        Check(rehearsal.CurrentNode.parameters.subject == NodeParameters.PlayerShip && rehearsal.CurrentNode.parameters.planarDistance,
            "sailing binds the player ship and counts horizontal distance");
        rehearsal.Stop();
        var oldTravel = puzzle.Add("wait_travel", Vector2.zero);
        oldTravel.parameters.subject = NodeParameters.PlayerObject;
        Check(string.IsNullOrEmpty(puzzle.Clone().Find(oldTravel.id).authoringType), "existing non-ship movement keeps its original meaning");

        VerifyEncounters(Check);
        VerifyDialogue(Check);

        string result = string.Join("\n", report);
        Directory.CreateDirectory("Captures");
        File.WriteAllText("Captures/FlowStudioVerification.txt", result);
        return result;
    }

    private static void VerifyDialogue(Action<bool, string> check)
    {
        // Old「角色说话」 nodes load as one-line dialogues; a typed speaker name stays in the remarks.
        var legacy = FlowDocument.Empty("event", "旧台词");
        var say = legacy.Add("wait_confirmation", Vector2.zero);
        say.authoringType = "say";
        say.parameters.speaker = "巨人";
        say.parameters.note = "又是你！";
        legacy.Connect(legacy.entry, "next", say.id);
        legacy.Connect(say.id, "next", legacy.nodes.Single(n => n.type == "end").id);
        var migrated = FlowDocument.FromJson(legacy.ToJson()).Find(say.id);
        check(migrated.type == NodeCatalog.Dialogue && migrated.parameters.lines.Single().text == "又是你！" &&
            !migrated.parameters.narration && migrated.remarks.Contains("巨人"), "old speech nodes become dialogue nodes");
        check(FlowValidation.ParameterIssues(legacy, FlowDocument.FromJson(legacy.ToJson()).Find(say.id), null)
            .Any(issue => issue.Contains("说话者")), "a migrated named speaker must be reconnected");

        // Replies become exits; the chosen reply decides the route.
        var talk = FlowDocument.Empty("event", "对话");
        var end = talk.nodes.Single(n => n.type == "end");
        var dialogue = talk.Add(NodeCatalog.Dialogue, Vector2.zero);
        dialogue.parameters.narration = true;
        dialogue.parameters.lines[0].text = "第一句";
        dialogue.parameters.lines.Add(new DialogueLine { text = "第二句" });
        check(NodeCatalog.For(dialogue).ports.SequenceEqual(new[] { "next" }), "a dialogue without replies has one exit");
        dialogue.parameters.choices.Add(new DialogueChoice { text = "帮忙" });
        dialogue.parameters.choices.Add(new DialogueChoice { text = "离开" });
        var spec = NodeCatalog.For(dialogue);
        check(spec.ports.Length == 2 && spec.portLabels[1] == "离开", "each reply is a named exit");
        var refuse = talk.Add("end", new Vector2(300, 100));
        refuse.parameters.success = false;
        talk.Connect(talk.entry, "next", dialogue.id);
        talk.Connect(dialogue.id, spec.ports[0], end.id);
        talk.Connect(dialogue.id, spec.ports[1], refuse.id);
        var errors = FlowValidation.Check(talk);
        check(errors.Count == 0, "dialogue flow validates: " + string.Join(" / ", errors));
        var actions = new SimulationActions();
        var session = new FlowSession(talk, _ => null, actions);
        session.Advance(0);
        check(session.CurrentNode?.type == NodeCatalog.Dialogue, "the flow waits on the dialogue");
        actions.Resolve(spec.ports[1]);
        session.Advance(0);
        check(session.Status == SessionStatus.Failed, "the chosen reply follows its exit");

        dialogue.parameters.narration = false;
        check(FlowValidation.ParameterIssues(talk, dialogue, null).Any(issue => issue.Contains("说话者")), "a speaking dialogue needs a speaker");
        dialogue.parameters.choices[1].text = "帮忙";
        check(FlowValidation.ParameterIssues(talk, dialogue, null).Any(issue => issue.Contains("重复")), "duplicate replies are reported");

        // A speaker point inside an encounter must be released before the dialogue.
        var appear = talk.Add(NodeCatalog.EncounterAppear, Vector2.zero);
        dialogue.parameters.choices[1].text = "离开";
        dialogue.parameters.speakers = new List<string> { NodeParameters.SpeakerOutput(appear.id, "巨人") };
        check(FlowValidation.CheckDetails(talk, null, null).Any(issue => issue.Node == dialogue && issue.Message.Contains("遭遇尚未出现")),
            "speakers from an encounter require the encounter first");
        var copy = talk.Clone().Find(dialogue.id);
        copy.parameters.RemapObjects(copy.type, reference => reference.Replace(appear.id, "copied"));
        check(copy.parameters.Speaker == NodeParameters.SpeakerOutput("copied", "巨人") &&
            NodeParameters.SpeakerName(copy.parameters.Speaker) == "巨人", "speaker references survive copying");
    }

    private static void VerifyEncounters(Action<bool, string> check)
    {
        // Flow side: release → command → wait, with the ignored-encounter refresh.
        var doc = FlowDocument.Empty("event", "遭遇验证");
        var end = doc.nodes.Single(n => n.type == "end");
        var appear = doc.Add(NodeCatalog.EncounterAppear, Vector2.zero);
        appear.parameters.prefabGuid = "verification";
        var command = doc.Add(NodeCatalog.PieceCommand, Vector2.zero);
        command.parameters.piece = "羊";
        command.parameters.pieceAction = "允许捕获";
        var wait = doc.Add(NodeCatalog.WaitPiece, Vector2.zero);
        wait.parameters.piece = "计数器";
        wait.parameters.pieceAction = "到数";
        doc.Connect(doc.entry, "next", appear.id);
        doc.Connect(appear.id, "next", command.id);
        doc.Connect(command.id, "next", wait.id);
        doc.Connect(wait.id, "next", end.id);
        check(FlowValidation.Check(doc).Count == 0, "encounter flow validates");
        var early = doc.Clone();
        early.Connect(early.entry, "next", early.nodes.Single(n => n.type == NodeCatalog.PieceCommand).id);
        check(FlowValidation.Check(early).Any(issue => issue.Contains("放出遭遇")), "pieces cannot be used before the encounter appears");

        var actions = new SimulationActions();
        var session = new FlowSession(doc, null, actions);
        session.Advance(0);
        check(session.CurrentNode?.id == wait.id && session.EncounterActive, "commands run instantly and the flow waits on the piece");
        session.RefreshEncounter();
        check(session.CurrentNode?.id == wait.id && session.Log.Any(line => line.Contains("遭遇重新出现")) &&
              actions.Effects.Count(effect => effect.StartsWith("放出遭遇")) == 2, "ignoring the encounter replays the event from its start");
        session.Advance(0, 1);
        actions.Resolve("next");
        session.Advance(0);
        check(session.Status == SessionStatus.Completed && !session.EncounterActive, "the event completes once the piece reports");

        // Piece side: declared vocabulary, latching and scene wiring.
        var root = new GameObject("encounter-verification");
        try
        {
            root.AddComponent<WhiteWhale.Encounters.Encounter>();
            var counter = new GameObject("计数器").AddComponent<WhiteWhale.Encounters.CounterPiece>();
            counter.transform.SetParent(root.transform);
            check(counter.Commands.SequenceEqual(new[] { "加一", "减一", "清零" }) && counter.Events.Contains("到数"),
                "pieces declare commands and events in designer words");
            check(WhiteWhale.Encounters.FlowPiece.Named(root, "计数器").Single() == counter, "pieces are found by name inside the encounter");
            counter.Execute("加一");
            check(counter.HasHappened("到数") && counter.Count == 1, "a reached counter stays reached for later waits");
            check(!counter.Execute("不存在的指令"), "unknown commands are rejected");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }
}
