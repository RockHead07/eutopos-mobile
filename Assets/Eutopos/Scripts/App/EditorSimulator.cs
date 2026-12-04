using UnityEngine;
using UnityEngine.InputSystem;

namespace Eutopos.App
{
    /// <summary>
    /// Play mode di editor (spesifikasi 2026-10-21 bagian 9): kamera berjalan dengan WASD (Shift lebih cepat),
    /// tombol kanan mouse + gerak untuk menoleh, ketinggian mata tetap. BuildingRoot identitas, jadi B = dunia.
    /// </summary>
    public sealed class EditorSimulator : MonoBehaviour
    {
        public const float EyeHeightM = 1.3f;
        const float WalkMps = 1.4f, FastMps = 3f, LookDegPerPx = 0.15f;
        float yaw, pitch;

        /// <summary>Posisi berikutnya di bidang lantai; move.x = geser kanan, move.y = maju.</summary>
        public static Vector3 Step(Vector3 pos, float yawDeg, Vector2 move, float dt, float speedMps)
        {
            float r = yawDeg * Mathf.Deg2Rad;
            var forward = new Vector3(Mathf.Sin(r), 0f, Mathf.Cos(r));
            var right = new Vector3(Mathf.Cos(r), 0f, -Mathf.Sin(r));
            var next = pos + (forward * move.y + right * move.x) * speedMps * dt;
            next.y = EyeHeightM;
            return next;
        }

        public void PlaceAt(Vector2 floorB)
        {
            transform.position = new Vector3(floorB.x, EyeHeightM, floorB.y);
        }

        void Start()
        {
            yaw = transform.eulerAngles.y;
            transform.position = Step(transform.position, yaw, Vector2.zero, 0f, 0f);
        }

        void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                var d = mouse.delta.ReadValue();
                yaw += d.x * LookDegPerPx;
                pitch = Mathf.Clamp(pitch - d.y * LookDegPerPx, -60f, 60f);
            }
            var move = Vector2.zero;
            if (kb != null)
            {
                if (kb.wKey.isPressed) move.y += 1;
                if (kb.sKey.isPressed) move.y -= 1;
                if (kb.dKey.isPressed) move.x += 1;
                if (kb.aKey.isPressed) move.x -= 1;
            }
            float speed = kb != null && kb.leftShiftKey.isPressed ? FastMps : WalkMps;
            transform.position = Step(transform.position, yaw, move.normalized, Time.deltaTime, speed);
            transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
        }
    }
}
