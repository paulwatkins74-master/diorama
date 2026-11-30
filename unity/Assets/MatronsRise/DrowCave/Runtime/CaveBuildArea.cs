using UnityEngine;

namespace MatronsRise.DrowCave
{
    /// <summary>
    /// Marks the flat, clear floor where buildings go. The floor inside this circle is exactly at
    /// this object's height (y = 0 by default), with no rocks or fungus on it.
    /// Draws an outline in the Scene view; invisible in the game.
    /// </summary>
    public class CaveBuildArea : MonoBehaviour
    {
        public float radius = 45f;
        public Color gizmoColor = new Color(0.85f, 0.7f, 0.35f, 0.9f);

        /// <summary>True if a world point (ignoring height) is on the flat building floor.</summary>
        public bool Contains(Vector3 worldPos, float margin = 0f)
        {
            Vector3 d = worldPos - transform.position;
            d.y = 0f;
            return d.magnitude <= radius - margin;
        }

        /// <summary>Snaps a point onto the flat floor height.</summary>
        public Vector3 SnapToFloor(Vector3 worldPos)
        {
            worldPos.y = transform.position.y;
            return worldPos;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = gizmoColor;
            const int seg = 96;
            Vector3 c = transform.position + Vector3.up * 0.05f;
            for (int i = 0; i < seg; i++)
            {
                float a0 = i * Mathf.PI * 2f / seg, a1 = (i + 1) * Mathf.PI * 2f / seg;
                Gizmos.DrawLine(c + new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * radius,
                                c + new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * radius);
            }
            Gizmos.DrawLine(c + Vector3.left * 2f, c + Vector3.right * 2f);
            Gizmos.DrawLine(c + Vector3.back * 2f, c + Vector3.forward * 2f);
        }
    }
}
