using UnityEngine;
using WhiteWhale.Flow;

namespace WhiteWhale.Encounters
{
    /// <summary>A creature or item that can board the ship and continue as a room object.</summary>
    [AddComponentMenu("遭遇/可登船生物"), RequireComponent(typeof(FlowTransferable))]
    public sealed class BoardingPiece : FlowPiece
    {
        [SerializeField, Tooltip("房间里的位置名称（房间位置组件上的名字）。")] private string roomSpot = "房间入口";
        public override string KindLabel => "可登船生物";

        protected override void Define(PieceDefinition piece)
        {
            piece.Command("进入房间", Board);
            piece.Event("已进入房间");
        }

        private void Board()
        {
            var destination = RoomSpot.Find(roomSpot);
            if (destination == null)
            {
                Debug.LogError(PieceName + "：房间里找不到位置「" + roomSpot + "」。", this);
                return;
            }
            var owner = Owner;
            GetComponent<FlowTransferable>().MoveToRoom(destination);
            if (owner != null) owner.Depart(gameObject);
            Emit("已进入房间");
        }
    }
}
