using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace WhiteWhale.Dialogue
{
    /// <summary>One dialogue handed to the view: who says it, the lines, and optional replies.</summary>
    public sealed class DialogueRun
    {
        public GameObject Speaker { get; }
        public SpeakerPoint Point { get; }
        public IReadOnlyList<string> Lines { get; }
        public IReadOnlyList<string> Choices { get; }
        public bool Narration => Speaker == null;
        public bool Finished { get; internal set; }
        /// <summary>Index of the chosen reply, or -1 when the dialogue has no replies.</summary>
        public int Choice { get; internal set; } = -1;
        internal bool Cancelled { get; private set; }

        public DialogueRun(GameObject speaker, IReadOnlyList<string> lines, IReadOnlyList<string> choices)
        {
            Speaker = speaker;
            Point = speaker != null ? speaker.GetComponentInChildren<SpeakerPoint>(true) : null;
            Lines = lines;
            Choices = choices ?? new string[0];
        }

        public void Cancel() => Cancelled = true;
    }

    /// <summary>
    /// 对话气泡：气泡跟着说话者头顶在屏幕上的位置走，字逐个蹦出并伴随蹦字音效。
    /// Enter：正在蹦字时直接显示整句，显示完后进入下一句；有选项时按数字键选择。
    /// 同时有多段对话时依次播放。海上的说话者经桌面显示映射到桌上的位置。
    /// </summary>
    [DisallowMultipleComponent, AddComponentMenu("对话/对话气泡界面")]
    public sealed class DialogueView : MonoBehaviour
    {
        [Header("文字")]
        [SerializeField, Tooltip("留空时使用系统中文字体（微软雅黑）。换像素字体时放在这里。")]
        private Font font;
        [SerializeField, Min(8)] private int fontSize = 26;
        [SerializeField, Min(120f)] private float maxBubbleWidth = 560f;
        [SerializeField, Min(1f), Tooltip("说话点没有设置时的蹦字速度（每秒几个字）。")]
        private float defaultCharactersPerSecond = 28f;
        [SerializeField, Min(0f)] private float commaPause = 0.12f;
        [SerializeField, Min(0f)] private float sentencePause = 0.32f;

        [Header("音效")]
        [SerializeField, Tooltip("说话点没有指定嗓音时使用。留空时使用内置的方波蹦字音。")]
        private AudioClip defaultVoice;
        [SerializeField, Range(0f, 1f)] private float narrationVolume = 0.35f;

        [Header("气泡")]
        [SerializeField, Min(0f), Tooltip("气泡底部离说话点的屏幕距离。")]
        private float headGap = 26f;
        [SerializeField, Min(0f)] private float screenMargin = 14f;
        [SerializeField, Min(0.01f)] private float popDuration = 0.16f;

        private static readonly Color Ink = new Color(0.96f, 0.93f, 0.86f);
        private static readonly Color Paper = new Color(0.07f, 0.09f, 0.12f, 0.96f);
        private static readonly Color Accent = new Color(0.98f, 0.78f, 0.45f);
        private const string ShortPauses = "，,、；;：:";
        private const string LongPauses = "。.！!？?…~～";
        private const float PaddingX = 22f, PaddingY = 16f, Border = 3f, TailSize = 16f;

        private static DialogueView instance;
        private readonly List<DialogueRun> queue = new List<DialogueRun>();
        private DialogueRun current;
        private int lineIndex, shown, blips, startedFrame;
        private float progress, pauseUntil, popStarted, closing = -1f;
        private bool lineDone;
        private string line = "";

        private RectTransform canvasRect, bubble, body, nameRect, hintRect, tailOuter, tailInner;
        private Text bodyText, nameText, hintText;
        private Font runtimeFont;
        private AudioSource[] voices;
        private int nextVoice;
        private AudioClip builtInBlip;
        private Vector3 boundsOffset;

        public static DialogueView Ensure(Scene scene)
        {
            if (instance != null) return instance;
            instance = FindAnyObjectByType<DialogueView>();
            if (instance != null) return instance;
            var host = new GameObject("Dialogue View");
            if (scene.IsValid() && scene.isLoaded) SceneManager.MoveGameObjectToScene(host, scene);
            return instance = host.AddComponent<DialogueView>();
        }

        public DialogueRun Show(GameObject speaker, IReadOnlyList<string> lines, IReadOnlyList<string> choices)
        {
            var run = new DialogueRun(speaker, lines, choices);
            queue.Add(run);
            return run;
        }

        private void Awake()
        {
            if (instance == null) instance = this;
            BuildInterface();
            voices = new AudioSource[4];
            for (int i = 0; i < voices.Length; i++)
            {
                voices[i] = gameObject.AddComponent<AudioSource>();
                voices[i].playOnAwake = false;
                voices[i].spatialBlend = 0f;
            }
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
            if (runtimeFont != null) Destroy(runtimeFont);
            if (builtInBlip != null) Destroy(builtInBlip);
        }

        private void Update()
        {
            queue.RemoveAll(run => run.Cancelled && run != current);
            if (current == null)
            {
                if (queue.Count == 0) return;
                Begin(queue[0]);
            }
            if (current.Cancelled) { Close(); return; }
            if (closing >= 0f)
            {
                if (Time.unscaledTime - closing >= popDuration * 0.6f) Close();
                else Place(1f - (Time.unscaledTime - closing) / (popDuration * 0.6f));
                return;
            }
            Type();
            HandleInput();
            Place(Pop());
        }

        // ---------- flow of a dialogue ----------

        private void Begin(DialogueRun run)
        {
            current = run;
            closing = -1f;
            startedFrame = Time.frameCount;
            popStarted = Time.unscaledTime;
            boundsOffset = TopOfBounds(run.Speaker);
            nameText.text = run.Narration ? "" : run.Point != null ? run.Point.SpeakerName : run.Speaker.name;
            canvasRect.gameObject.SetActive(true);
            StartLine(0);
        }

        private void StartLine(int index)
        {
            lineIndex = index;
            line = current.Lines.Count > index ? current.Lines[index] ?? "" : "";
            shown = 0; blips = 0; progress = 0f; pauseUntil = 0f;
            lineDone = line.Length == 0;
            bool last = index >= current.Lines.Count - 1;
            if (last && current.Choices.Count > 0)
            {
                var options = new StringBuilder();
                for (int i = 0; i < current.Choices.Count; i++)
                    options.Append(i == 0 ? "" : "\n").Append(i + 1).Append("  ").Append(current.Choices[i]);
                hintText.text = options.ToString();
                hintText.alignment = TextAnchor.UpperLeft;
            }
            else
            {
                hintText.text = last ? "■" : "▼";
                hintText.alignment = TextAnchor.UpperRight;
            }
            Layout();
            RenderText();
            if (index > 0) popStarted = Time.unscaledTime - popDuration * 0.6f;
        }

        private void Type()
        {
            if (lineDone) return;
            float now = Time.unscaledTime;
            if (now < pauseUntil) return;
            float speed = current.Point != null ? current.Point.CharactersPerSecond : defaultCharactersPerSecond;
            progress += Time.unscaledDeltaTime * speed;
            while (progress >= 1f && shown < line.Length)
            {
                progress -= 1f;
                char c = line[shown++];
                Blip(c);
                if (shown < line.Length && (ShortPauses.IndexOf(c) >= 0 || LongPauses.IndexOf(c) >= 0))
                {
                    pauseUntil = now + (LongPauses.IndexOf(c) >= 0 ? sentencePause : commaPause);
                    progress = 0f;
                    break;
                }
            }
            if (shown >= line.Length) lineDone = true;
            RenderText();
        }

        private void HandleInput()
        {
            var keys = Keyboard.current;
            if (keys == null || !Application.isFocused || Time.frameCount == startedFrame) return;
            bool last = lineIndex >= current.Lines.Count - 1;
            if (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame)
            {
                if (!lineDone) { shown = line.Length; lineDone = true; RenderText(); }
                else if (!last) StartLine(lineIndex + 1);
                else if (current.Choices.Count == 0) Finish(-1);
                return;
            }
            if (!lineDone || !last || current.Choices.Count == 0) return;
            for (int i = 0; i < current.Choices.Count && i < 9; i++)
                if (keys[Key.Digit1 + i].wasPressedThisFrame || keys[Key.Numpad1 + i].wasPressedThisFrame)
                {
                    Finish(i);
                    return;
                }
        }

        private void Finish(int choice)
        {
            current.Choice = choice;
            current.Finished = true;
            closing = Time.unscaledTime;
        }

        private void Close()
        {
            queue.Remove(current);
            current = null;
            closing = -1f;
            canvasRect.gameObject.SetActive(false);
        }

        // ---------- text and sound ----------

        private void RenderText()
        {
            // The hidden rest keeps its place, so line breaks and the bubble size do not jump while typing.
            string visible = line.Substring(0, shown), hidden = line.Substring(shown);
            bodyText.text = hidden.Length == 0 ? visible : visible + "<color=#00000000>" + hidden + "</color>";
            hintText.color = lineDone ? (current.Choices.Count > 0 && lineIndex >= current.Lines.Count - 1 ? Accent : Ink) : Color.clear;
        }

        private void Blip(char c)
        {
            if (char.IsWhiteSpace(c) || char.IsPunctuation(c) || char.IsSymbol(c)) return;
            var point = current.Point;
            int every = point != null ? point.CharactersPerBlip : 2;
            if (blips++ % every != 0) return;
            var clip = point != null && point.Voice != null ? point.Voice : defaultVoice != null ? defaultVoice : BuiltInBlip();
            var source = voices[nextVoice = (nextVoice + 1) % voices.Length];
            float jitter = point != null ? point.PitchJitter : 0.06f;
            source.pitch = (point != null ? point.Pitch : 1f) + Random.Range(-jitter, jitter);
            source.volume = point != null ? point.Volume : narrationVolume;
            source.clip = clip;
            source.Play();
        }

        /// <summary>A short decaying square wave: the classic console text blip.</summary>
        private AudioClip BuiltInBlip()
        {
            if (builtInBlip != null) return builtInBlip;
            const int rate = 44100;
            int length = Mathf.RoundToInt(rate * 0.045f);
            var samples = new float[length];
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / rate;
                float square = Mathf.Repeat(t * 620f, 1f) < 0.5f ? 1f : -1f;
                float envelope = Mathf.Exp(-t * 70f) * Mathf.Clamp01(i / 40f);
                samples[i] = square * envelope * 0.22f;
            }
            builtInBlip = AudioClip.Create("蹦字音", length, 1, rate, false);
            builtInBlip.SetData(samples, 0);
            return builtInBlip;
        }

        // ---------- layout and placement ----------

        private void Layout()
        {
            float textWidth = Mathf.Min(maxBubbleWidth - PaddingX * 2, Measure(bodyText, line, 0f).x + 2f);
            float hintWidth = Measure(hintText, hintText.text, 0f).x + 2f;
            textWidth = Mathf.Max(textWidth, Mathf.Min(hintWidth, maxBubbleWidth - PaddingX * 2), 60f);
            float textHeight = Measure(bodyText, line.Length == 0 ? " " : line, textWidth).y;
            float hintHeight = Measure(hintText, hintText.text, textWidth).y;
            float nameHeight = nameText.text.Length == 0 ? 0f : Measure(nameText, nameText.text, textWidth).y + 4f;

            body.sizeDelta = new Vector2(textWidth, textHeight);
            body.anchoredPosition = new Vector2(PaddingX, -PaddingY - nameHeight);
            nameRect.sizeDelta = new Vector2(textWidth, nameHeight);
            nameRect.anchoredPosition = new Vector2(PaddingX, -PaddingY + 2f);
            hintRect.sizeDelta = new Vector2(textWidth, hintHeight);
            hintRect.anchoredPosition = new Vector2(PaddingX, -PaddingY - nameHeight - textHeight - 6f);
            bubble.sizeDelta = new Vector2(textWidth + PaddingX * 2, PaddingY * 2 + nameHeight + textHeight + 6f + hintHeight);
        }

        private static Vector2 Measure(Text text, string content, float width)
        {
            var settings = text.GetGenerationSettings(new Vector2(width, 0f));
            settings.horizontalOverflow = width <= 0f ? HorizontalWrapMode.Overflow : HorizontalWrapMode.Wrap;
            var generator = text.cachedTextGeneratorForLayout;
            float scale = text.pixelsPerUnit;
            return new Vector2(generator.GetPreferredWidth(content, settings) / scale, generator.GetPreferredHeight(content, settings) / scale);
        }

        private float Pop()
        {
            float t = Mathf.Clamp01((Time.unscaledTime - popStarted) / popDuration);
            const float overshoot = 1.9f;
            t -= 1f;
            return 1f + t * t * ((overshoot + 1f) * t + overshoot);
        }

        private void Place(float scale)
        {
            bubble.localScale = Vector3.one * Mathf.Max(0.01f, scale);
            Vector2 half = canvasRect.rect.size * 0.5f, size = bubble.sizeDelta;
            if (current.Narration || !TryAnchor(out Vector2 anchor))
            {
                bubble.anchoredPosition = new Vector2(0f, -half.y + screenMargin + 70f + size.y * 0.5f);
                tailOuter.gameObject.SetActive(false);
                return;
            }
            Vector2 center = anchor + new Vector2(0f, headGap + size.y * 0.5f);
            Vector2 limit = half - size * 0.5f - Vector2.one * screenMargin;
            center = new Vector2(Mathf.Clamp(center.x, -limit.x, limit.x), Mathf.Clamp(center.y, -limit.y, limit.y));
            bubble.anchoredPosition = center;

            // Tail on the bubble edge nearest to the speaker. A diamond reads as pointing in any direction.
            Vector2 local = anchor - center, edge = size * 0.5f;
            bool inside = Mathf.Abs(local.x) < edge.x && Mathf.Abs(local.y) < edge.y;
            tailOuter.gameObject.SetActive(!inside);
            if (inside) return;
            float inset = TailSize;
            Vector2 tail = new Vector2(Mathf.Clamp(local.x, -edge.x + inset, edge.x - inset), Mathf.Clamp(local.y, -edge.y + inset, edge.y - inset));
            if (Mathf.Abs(local.y) / edge.y >= Mathf.Abs(local.x) / edge.x) tail.y = Mathf.Sign(local.y) * edge.y;
            else tail.x = Mathf.Sign(local.x) * edge.x;
            tailOuter.anchoredPosition = tail;
            tailInner.anchoredPosition = tail - tail.normalized * Border * 1.2f;
        }

        private bool TryAnchor(out Vector2 anchor)
        {
            anchor = default;
            var speaker = current.Speaker;
            var camera = Camera.main;
            if (speaker == null || camera == null) return false;
            Vector3 world = current.Point != null ? current.Point.transform.position : speaker.transform.TransformPoint(boundsOffset);
            world = ToTable(world, speaker.scene);
            Vector3 screen = camera.WorldToScreenPoint(world);
            if (screen.z < 0f)
            {
                // Behind the camera: push it to the opposite edge so the bubble clamps on the side the speaker is.
                Vector2 middle = new Vector2(Screen.width, Screen.height) * 0.5f;
                Vector2 away = middle - (Vector2)screen;
                screen = middle + away.normalized * Mathf.Max(Screen.width, Screen.height) * 2f;
            }
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out anchor);
        }

        /// <summary>Ocean objects live far away; the table shows them through its display mapping.</summary>
        private static Vector3 ToTable(Vector3 world, Scene scene)
        {
            foreach (var display in FindObjectsByType<OceanTableDisplay>(FindObjectsSortMode.None))
                if (display.SourceRoot != null && display.SourceRoot.gameObject.scene == scene)
                    return display.DisplayMatrix.MultiplyPoint3x4(world);
            return world;
        }

        private static Vector3 TopOfBounds(GameObject speaker)
        {
            if (speaker == null) return Vector3.zero;
            var renderers = speaker.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return Vector3.zero;
            Bounds bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            return speaker.transform.InverseTransformPoint(new Vector3(bounds.center.x, bounds.max.y, bounds.center.z));
        }

        private void BuildInterface()
        {
            if (font == null)
                font = runtimeFont = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "Noto Sans CJK SC", "Arial" }, fontSize);

            var canvasObject = new GameObject("Dialogue Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 200;
            canvas.pixelPerfect = true;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasRect = (RectTransform)canvasObject.transform;

            tailOuter = Block("Tail", canvasRect, Ink, TailSize * 1.5f);
            bubble = Block("Bubble", canvasRect, Ink, 0f);
            var fill = Block("Fill", bubble, Paper, 0f);
            fill.anchorMin = Vector2.zero; fill.anchorMax = Vector2.one;
            fill.offsetMin = Vector2.one * Border; fill.offsetMax = -Vector2.one * Border;
            tailInner = Block("Tail Fill", canvasRect, Paper, TailSize * 1.5f - Border * 2.4f);
            // Tails follow the bubble in canvas space.
            tailOuter.SetParent(bubble, false); tailInner.SetParent(bubble, false);
            tailOuter.SetAsFirstSibling();
            tailInner.SetAsLastSibling();
            tailInner.gameObject.SetActive(true);

            nameText = Label("Name", Mathf.RoundToInt(fontSize * 0.7f), Accent, out nameRect);
            bodyText = Label("Text", fontSize, Ink, out body);
            hintText = Label("Hint", Mathf.RoundToInt(fontSize * 0.8f), Ink, out hintRect);
            canvasObject.SetActive(false);
        }

        private RectTransform Block(string name, RectTransform parent, Color color, float size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = Vector2.one * size;
            if (size > 0f) rect.localRotation = Quaternion.Euler(0f, 0f, 45f);
            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return rect;
        }

        private Text Label(string name, int size, Color color, out RectTransform rect)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            rect = (RectTransform)go.transform;
            rect.SetParent(bubble, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            var text = go.GetComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.supportRichText = true;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.lineSpacing = 1.1f;
            return text;
        }
    }
}
