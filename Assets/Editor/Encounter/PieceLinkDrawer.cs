using System.Linq;
using UnityEditor;
using UnityEngine;
using WhiteWhale.Encounters;

/// <summary>Shows scene wiring as "when [event] → [piece] runs [command]" with dropdowns taken from the pieces themselves.</summary>
[CustomPropertyDrawer(typeof(PieceLink))]
public sealed class PieceLinkDrawer : PropertyDrawer
{
    private const float Gap = 4f;

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
        EditorGUIUtility.singleLineHeight * 2 + Gap;

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        var owner = property.serializedObject.targetObject as FlowPiece;
        var when = property.FindPropertyRelative(nameof(PieceLink.when));
        var target = property.FindPropertyRelative(nameof(PieceLink.target));
        var command = property.FindPropertyRelative(nameof(PieceLink.command));
        float line = EditorGUIUtility.singleLineHeight;
        var top = new Rect(position.x, position.y, position.width, line);
        var bottom = new Rect(position.x, position.y + line + Gap, position.width, line);

        EditorGUI.BeginProperty(position, label, property);
        float labelWidth = 44f;
        EditorGUI.LabelField(new Rect(top.x, top.y, labelWidth, line), "当");
        Popup(new Rect(top.x + labelWidth, top.y, top.width - labelWidth, line), when,
            owner != null ? owner.Events.ToArray() : new string[0], "（选择这块积木发生的事）");

        EditorGUI.LabelField(new Rect(bottom.x, bottom.y, labelWidth, line), "就让");
        float half = (bottom.width - labelWidth - Gap) / 2;
        EditorGUI.PropertyField(new Rect(bottom.x + labelWidth, bottom.y, half, line), target, GUIContent.none);
        var receiver = target.objectReferenceValue as FlowPiece ?? owner;
        Popup(new Rect(bottom.x + labelWidth + half + Gap, bottom.y, half, line), command,
            receiver != null ? receiver.Commands.ToArray() : new string[0], "（选择指令）");
        EditorGUI.EndProperty();
    }

    private static void Popup(Rect rect, SerializedProperty property, string[] options, string placeholder)
    {
        var shown = new[] { placeholder }.Concat(options).ToList();
        int index = Mathf.Max(0, shown.IndexOf(property.stringValue));
        if (index == 0 && !string.IsNullOrEmpty(property.stringValue))
        {
            shown.Add(property.stringValue + "（不可用）");
            index = shown.Count - 1;
        }
        int picked = EditorGUI.Popup(rect, index, shown.ToArray());
        if (picked != index) property.stringValue = picked == 0 || picked >= options.Length + 1 ? "" : options[picked - 1];
    }
}
