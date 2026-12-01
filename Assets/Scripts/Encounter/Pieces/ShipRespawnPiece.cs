using UnityEngine;

namespace WhiteWhale.Encounters
{
    [AddComponentMenu("遭遇/船重生点")]
    public sealed class ShipRespawnPiece : FlowPiece
    {
        public override string KindLabel => "船重生点";

        protected override void Define(PieceDefinition piece)
        {
            piece.Command("把船送到这里", SendShip);
            piece.Event("船已送达");
        }

        private void SendShip()
        {
            var ship = Ship;
            if (ship == null) return;
            Vector3 position = new Vector3(transform.position.x, ship.position.y, transform.position.z);
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            Quaternion rotation = forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward) : ship.rotation;
            var body = ship.GetComponent<Rigidbody>();
            if (body != null)
            {
                if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
                body.position = position;
                body.rotation = rotation;
            }
            ship.SetPositionAndRotation(position, rotation);
            Emit("船已送达");
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, 2f);
            Gizmos.DrawRay(transform.position, transform.forward * 6f);
        }
    }
}
