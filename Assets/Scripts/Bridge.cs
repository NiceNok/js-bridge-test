using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Тестовый event-based bridge для интеграции Unity WebGL в Honeytoons.
/// Транспорт — НЕ http. Обмен идёт через CustomEvent / postMessage
/// между Unity и родительской веб-страницей.
///
/// Флоу платежа:
///   Unity  -> emit  "unity:payment:spend"      { user, amount, request_id }
///   Page   -> emit  "honeytoon:payment:approved" { ... , request_id }
///   Unity  <- ловит approved, показывает payload в нижней панели.
///
/// Повесить на пустой GameObject. Компонент сам переименует его в "Bridge"
/// (SendMessage из jslib ищет объект строго по этому имени) и построит UI.
/// </summary>
public class Bridge : MonoBehaviour
{
    private const string BRIDGE_OBJECT_NAME = "Bridge";

    // Имена событий контракта
    private const string EVT_SPEND    = "unity:payment:spend";
    private const string EVT_APPROVED = "honeytoon:payment:approved";
    private const string EVT_DECLINED = "honeytoon:payment:declined";

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void Bridge_Emit(string eventName, string payloadJson);
    [DllImport("__Internal")] private static extern void Bridge_Listen(string eventNamesJson);
#endif

    [Header("Test defaults")]
    [SerializeField] private int userId = 12345;
    [SerializeField] private int amount = 8;

    // --- UI ---
    private InputField _userInput;
    private InputField _amountInput;
    private Text _logText;
    private Font _font;

    private readonly List<string> _logLines = new List<string>();
    private const int MAX_LOG_LINES = 16;

    // request_id последнего отправленного spend — для сопоставления ответа
    private string _lastRequestId;

    // ====================================================================
    //  LIFECYCLE
    // ====================================================================

    private void Awake()
    {
        gameObject.name = BRIDGE_OBJECT_NAME;
        LoadFont();
        BuildUI();

        // Подписываемся на входящие события от Honeytoons-стороны.
        // jslib ждёт чистый JSON-массив строк.
        string namesJson = $"[\"{EVT_APPROVED}\",\"{EVT_DECLINED}\"]";

#if UNITY_WEBGL && !UNITY_EDITOR
        Bridge_Listen(namesJson);
        Log("Listening: approved / declined");
        Log("Mode: WebGL self-test (built-in stub)");
#else
        Log("Mode: Editor — send/receive simulated locally");
#endif
        Log("Ready.");
    }

    // ====================================================================
    //  OUTGOING — Unity -> Honeytoons
    // ====================================================================

    public void SendSpend()
    {
        int user = ParseIntOr(_userInput.text, userId);
        int amt = ParseIntOr(_amountInput.text, amount);

        _lastRequestId = Guid.NewGuid().ToString();

        // Собираем payload вручную (JsonUtility не умеет анонимные поля красиво)
        string payload =
            $"{{\"user\":{user},\"amount\":{amt},\"request_id\":\"{_lastRequestId}\"}}";

        Log($"<color=#66aaff>→ send {EVT_SPEND}</color>");
        Log($"   {payload}");

#if UNITY_WEBGL && !UNITY_EDITOR
        Bridge_Emit(EVT_SPEND, payload);
#else
        // В редакторе нет Honeytoons-стороны — эмулируем ответ approved
        SimulateApprovedInEditor(user, amt, _lastRequestId);
#endif
    }

    // ====================================================================
    //  INCOMING — Honeytoons -> Unity (вызывается из jslib через SendMessage)
    // ====================================================================

    public void OnBridgeEvent(string envelopeJson)
    {
        BridgeEnvelope envelope;
        try
        {
            envelope = JsonUtility.FromJson<BridgeEnvelope>(envelopeJson);
        }
        catch (Exception e)
        {
            Log($"<color=#ff6666>parse error: {e.Message}</color>");
            return;
        }

        // payload приходит как вложенный JSON-объект; JsonUtility отдаёт его строкой
        // через повторную сериализацию не пройдёт, поэтому показываем сырой envelope.
        string rawPayload = ExtractPayloadRaw(envelopeJson);

        if (envelope.@event == EVT_APPROVED)
        {
            Log($"<color=#66ff66>← {EVT_APPROVED}</color>");
            Log($"   {rawPayload}");
        }
        else if (envelope.@event == EVT_DECLINED)
        {
            Log($"<color=#ff6666>← {EVT_DECLINED}</color>");
            Log($"   {rawPayload}");
        }
        else
        {
            Log($"← {envelope.@event}");
            Log($"   {rawPayload}");
        }
    }

    // ====================================================================
    //  EDITOR SIMULATION
    // ====================================================================

#if UNITY_EDITOR
    private void SimulateApprovedInEditor(int user, int amt, string requestId)
    {
        string fakeEnvelope =
            $"{{\"event\":\"{EVT_APPROVED}\",\"payload\":{{\"user\":{user}," +
            $"\"new_balance\":{Mathf.Max(0, 100 - amt)},\"request_id\":\"{requestId}\"}}}}";

        OnBridgeEvent(fakeEnvelope);
    }
#endif

    // ====================================================================
    //  HELPERS
    // ====================================================================

    private static int ParseIntOr(string s, int fallback) =>
        int.TryParse(s, out int v) ? v : fallback;

    // Достаём подстроку payload из envelope без полноценного парсинга вложенного объекта
    private static string ExtractPayloadRaw(string envelopeJson)
    {
        const string key = "\"payload\":";
        int i = envelopeJson.IndexOf(key, StringComparison.Ordinal);
        if (i < 0) return envelopeJson;
        int start = i + key.Length;
        // отрезаем закрывающую } самого envelope
        string tail = envelopeJson.Substring(start).TrimEnd();
        if (tail.EndsWith("}")) tail = tail.Substring(0, tail.Length - 1).TrimEnd();
        return tail;
    }

    private void Log(string line)
    {
        _logLines.Add($"<color=#777777>{DateTime.Now:HH:mm:ss}</color> {line}");
        while (_logLines.Count > MAX_LOG_LINES) _logLines.RemoveAt(0);
        if (_logText != null) _logText.text = string.Join("\n", _logLines);
        Debug.Log("[Bridge] " + line);
    }

    public void ClearLog()
    {
        _logLines.Clear();
        if (_logText != null) _logText.text = "";
    }

    // ====================================================================
    //  RUNTIME UI
    // ====================================================================

    private void LoadFont()
    {
        try { _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
        if (_font == null) { try { _font = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { } }
    }

    private void BuildUI()
    {
        if (FindObjectOfType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            es.transform.SetParent(transform);
        }

        var canvasGO = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGO.transform.SetParent(transform);
        var canvas = canvasGO.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGO.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(720, 1280);
        scaler.matchWidthOrHeight = 0.5f;

        var panel = CreateRect("Panel", canvasGO.transform);
        Stretch(panel, 20, 20, 20, 20);
        var bg = panel.gameObject.AddComponent<Image>();
        bg.color = new Color(0.08f, 0.08f, 0.1f, 0.95f);

        var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(16, 16, 16, 16);
        layout.spacing = 4;
        layout.childControlWidth = true;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = true;

        CreateLabel(panel, "JSBridge Tester", 28, FontStyle.Bold, 40);
        CreateLabel(panel,
            "send: unity:payment:spend\n" +
            "listen: honeytoon:payment:approved\n" +
            "listen: honeytoon:payment:declined",
            16, FontStyle.Italic, 66);

        CreateLabel(panel, "user:", 18, FontStyle.Normal, 24);
        _userInput = CreateInput(panel, userId.ToString(), 44);

        CreateLabel(panel, "amount:", 18, FontStyle.Normal, 24);
        _amountInput = CreateInput(panel, amount.ToString(), 44);

        var btnRow = CreateRect("Buttons", panel);
        SetHeight(btnRow, 60);
        var hLayout = btnRow.gameObject.AddComponent<HorizontalLayoutGroup>();
        hLayout.spacing = 4;
        hLayout.childControlWidth = true;
        hLayout.childControlHeight = true;
        hLayout.childForceExpandWidth = true;

        CreateButton(btnRow, "SPEND", new Color(0.2f, 0.6f, 0.35f), SendSpend);
        CreateButton(btnRow, "Clear", new Color(0.4f, 0.4f, 0.45f), ClearLog);

        var logBox = CreateRect("LogBox", panel);
        SetHeight(logBox, 620);
        var logBg = logBox.gameObject.AddComponent<Image>();
        logBg.color = new Color(0f, 0f, 0f, 0.6f);

        var logTextGO = CreateRect("LogText", logBox);
        Stretch(logTextGO, 12, 12, 12, 12);
        _logText = logTextGO.gameObject.AddComponent<Text>();
        _logText.font = _font;
        _logText.fontSize = 17;
        _logText.color = Color.white;
        _logText.alignment = TextAnchor.UpperLeft;
        _logText.horizontalOverflow = HorizontalWrapMode.Wrap;
        _logText.verticalOverflow = VerticalWrapMode.Truncate;
        _logText.supportRichText = true;
    }

    private RectTransform CreateRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    private static void Stretch(RectTransform rt, float l, float r, float t, float b)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(l, b); rt.offsetMax = new Vector2(-r, -t);
    }

    private static void SetHeight(RectTransform rt, float h)
    {
        var le = rt.gameObject.AddComponent<LayoutElement>();
        le.minHeight = h; le.preferredHeight = h;
    }

    private void CreateLabel(Transform parent, string text, int size, FontStyle style, float height)
    {
        var rt = CreateRect("Label", parent);
        SetHeight(rt, height);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = _font; t.text = text; t.fontSize = size; t.fontStyle = style;
        t.color = Color.white; t.alignment = TextAnchor.MiddleLeft;
    }

    private InputField CreateInput(Transform parent, string initialValue, float height)
    {
        var rt = CreateRect("Input", parent);
        SetHeight(rt, height);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = new Color(0.16f, 0.16f, 0.2f, 1f);

        var input = rt.gameObject.AddComponent<InputField>();
        var textRT = CreateRect("Text", rt);
        Stretch(textRT, 12, 12, 6, 6);
        var text = textRT.gameObject.AddComponent<Text>();
        text.font = _font; text.fontSize = 18; text.color = Color.white;
        text.alignment = TextAnchor.MiddleLeft; text.supportRichText = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;

        input.textComponent = text;
        input.text = initialValue;
        input.lineType = InputField.LineType.SingleLine;
        return input;
    }

    private void CreateButton(Transform parent, string label, Color color, Action onClick)
    {
        var rt = CreateRect("Btn_" + label, parent);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = color;
        var btn = rt.gameObject.AddComponent<Button>();
        btn.onClick.AddListener(() => onClick());

        var textRT = CreateRect("Text", rt);
        Stretch(textRT, 0, 0, 0, 0);
        var text = textRT.gameObject.AddComponent<Text>();
        text.font = _font; text.text = label; text.fontSize = 22;
        text.fontStyle = FontStyle.Bold; text.color = Color.white;
        text.alignment = TextAnchor.MiddleCenter;
    }

    // ====================================================================
    //  DTO
    // ====================================================================

    [Serializable] private class BridgeEnvelope { public string @event; }
}
