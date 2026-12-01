using System.Collections.Generic;
using UnityEngine;

namespace WhiteWhale.Encounters
{
    /// <summary>
    /// Root of an encounter prefab. Owns the rules every encounter shares: where it meets the
    /// water, when the player counts as having engaged it, refreshing when ignored, and cleanup.
    /// </summary>
    [DisallowMultipleComponent, AddComponentMenu("遭遇/遭遇")]
    public sealed class Encounter : MonoBehaviour
    {
        [SerializeField, Tooltip("对齐海面的点。留空时用遭遇根节点。")]
        private Transform waterline;
        [SerializeField, Min(1), Tooltip("船进入这个范围，就算玩家理会了这个遭遇。")]
        private float engageRadius = 40f;
        [SerializeField, Min(1), Tooltip("玩家未理会就驶出这个距离：遭遇收起，并从事件开头重新出现。\n事件结束后驶出这个距离：遭遇消失。")]
        private float leaveDistance = 150f;

        private readonly List<GameObject> departed = new List<GameObject>();
        private bool keepDeparted;

        public Transform Ship { get; private set; }
        public bool Engaged { get; private set; }
        public bool Finished { get; private set; }
        public float EngageRadius => engageRadius;
        public float LeaveDistance => leaveDistance;
        /// <summary>Offset from the waterline point to the root, for placing the root on the water.</summary>
        public Vector3 WaterlineOffset => waterline != null ? transform.position - waterline.position : Vector3.zero;
        public bool Ignored => !Engaged && !Finished && Ship != null && PlanarDistance() > leaveDistance;

        public void Bind(Transform ship) => Ship = ship;
        public void Finish() => Finished = true;

        /// <summary>Objects that left the encounter (for example a creature that boarded) are removed with it on reset.</summary>
        public void Depart(GameObject item)
        {
            if (item != null && !departed.Contains(item)) departed.Add(item);
        }

        public static Transform FindShip()
        {
            var ship = FindAnyObjectByType<ShipMovement>();
            return ship != null ? ship.transform : null;
        }

        private float PlanarDistance()
        {
            Vector3 offset = Ship.position - transform.position;
            offset.y = 0;
            return offset.magnitude;
        }

        private void Start()
        {
            if (Ship == null) Ship = FindShip();
        }

        private void Update()
        {
            if (Ship == null) return;
            float distance = PlanarDistance();
            if (!Engaged && distance <= engageRadius) Engaged = true;
            if (Finished && distance > leaveDistance)
            {
                keepDeparted = true;
                Destroy(gameObject);
            }
        }

        private void OnDestroy()
        {
            if (keepDeparted) return;
            foreach (var item in departed)
                if (item != null) Destroy(item);
        }

        private void OnDrawGizmosSelected()
        {
            DrawCircle(engageRadius, new Color(.4f, .9f, .6f));
            DrawCircle(leaveDistance, new Color(.9f, .6f, .3f));
        }

        private void DrawCircle(float radius, Color color)
        {
            Gizmos.color = color;
            Vector3 center = transform.position, previous = center + Vector3.right * radius;
            for (int i = 1; i <= 64; i++)
            {
                float angle = i * Mathf.PI * 2f / 64;
                var next = center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
        }
    }
}
