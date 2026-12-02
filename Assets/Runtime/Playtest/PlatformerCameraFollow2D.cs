using UnityEngine;
using MixedInitiativePCG.Controller;

namespace MixedInitiativePCG.Playtest
{
    /// <summary>
    /// Cámara 2D suave para Play Mode que encuadra el nivel generado y sigue al jugador dentro de los límites del mapa.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class PlatformerCameraFollow2D : MonoBehaviour
    {
        public Transform target;
        public MixedInitiativeLevelController controller;
        public float smoothSpeed = 8f;
        public float verticalPadding = 1.5f;

        private Camera _cam;

        private void Awake()
        {
            _cam = GetComponent<Camera>();
            _cam.orthographic = true;
        }

        private void Start()
        {
            if (controller == null)
            {
#if UNITY_2023_1_OR_NEWER
                controller = FindFirstObjectByType<MixedInitiativeLevelController>();
#else
                controller = FindObjectOfType<MixedInitiativeLevelController>();
#endif
            }

            if (target == null)
            {
#if UNITY_2023_1_OR_NEWER
                var p = FindFirstObjectByType<PlatformerPlayer2D>();
#else
                var p = FindObjectOfType<PlatformerPlayer2D>();
#endif
                if (p != null) target = p.transform;
            }

            if (controller != null && controller.currentMap != null)
            {
                _cam.orthographicSize = Mathf.Clamp(controller.currentMap.Height * 0.5f + verticalPadding, 5.5f, 10f);
                SnapToTarget();
            }
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying || target == null) return;
            Vector3 desired = ComputeClampedTargetPosition();
            transform.position = Vector3.Lerp(transform.position, desired, Time.deltaTime * smoothSpeed);
        }

        public void SnapToTarget()
        {
            if (target == null) return;
            transform.position = ComputeClampedTargetPosition();
        }

        private Vector3 ComputeClampedTargetPosition()
        {
            float z = transform.position.z;
            if (Mathf.Approximately(z, 0f)) z = -10f;

            if (controller == null || controller.currentMap == null || controller.targetTilemap == null || _cam == null)
                return new Vector3(target.position.x, target.position.y, z);

            var map = controller.currentMap;
            var tm = controller.targetTilemap;
            Vector3 minW = tm.CellToWorld(new Vector3Int(0, 0, 0));
            Vector3 maxW = tm.CellToWorld(new Vector3Int(map.Width, map.Height, 0));

            float halfH = _cam.orthographicSize;
            float halfW = halfH * _cam.aspect;

            float x = (maxW.x - minW.x <= halfW * 2f)
                ? (minW.x + maxW.x) * 0.5f
                : Mathf.Clamp(target.position.x, minW.x + halfW, maxW.x - halfW);

            float y = (maxW.y - minW.y <= halfH * 2f)
                ? (minW.y + maxW.y) * 0.5f
                : Mathf.Clamp(target.position.y, minW.y + halfH - 0.5f, maxW.y - halfH + 0.5f);

            return new Vector3(x, y, z);
        }
    }
}
