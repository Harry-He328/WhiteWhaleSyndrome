using UnityEngine;

/// <summary>桌前可拖拽装置的统一入口，输入层只认这个接口。</summary>
public interface ITabletopDragDevice
{
    /// <summary>装置现在能不能被操作。</summary>
    bool CanOperate { get; }

    /// <summary>拖动时指针位移的减速倍率。</summary>
    float DragSpeedMultiplier { get; }

    /// <summary>拖动时是否锁住视角，船舵需要，绳和炮不需要。</summary>
    bool LocksView { get; }

    /// <summary>开始拖动，返回 false 表示这次抓取无效。</summary>
    bool BeginDrag(Camera viewCamera);

    /// <summary>返回本次实际消耗的位移，光标和视角只使用这一部分。</summary>
    Vector2 Drag(Camera viewCamera, Vector2 previousPointer, Vector2 pointer);

    void EndDrag();
}
