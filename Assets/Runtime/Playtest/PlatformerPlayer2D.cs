using UnityEngine;
using MixedInitiativePCG.Controller;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MixedInitiativePCG.Playtest
{
    /// <summary>
    /// Controlador de personaje 2D para probar en Play Mode los niveles generados.
    /// Compatible con Unity 2022.3 LTS y Unity 6 (tanto New Input System como Legacy Input Manager).
    /// Calibra automáticamente su salto y velocidad con los parámetros de HeuristicWeights (H1 BFS).
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    [RequireComponent(typeof(BoxCollider2D))]
    public class PlatformerPlayer2D : MonoBehaviour
    {
        [Header("Referencias")]
        public PlatformerPlaytestManager playtestManager;
        public SpriteRenderer spriteRenderer;

        [Header("Calibración con Heurística H1 (BFS)")]
        [Tooltip("Ajusta automáticamente la altura de salto y velocidad horizontal según HeuristicWeights del controlador.")]
        public bool syncPhysicsWithHeuristics = true;

        [Header("Parámetros de Movimiento")]
        public float moveSpeed = 6.5f;
        public float jumpVelocity = 14.5f;
        public float gravityScale = 3.2f;
        [Range(0.2f, 0.9f)] public float jumpCutMultiplier = 0.5f;
        public float coyoteTime = 0.10f;
        public float jumpBufferTime = 0.12f;
        public float fallOutMarginY = -2.5f;

        private Rigidbody2D _rb;
        private BoxCollider2D _col;
        private float _moveInput;
        private bool _isGrounded;
        private float _coyoteTimer;
        private float _jumpBufferTimer;
        private float _dropThroughTimer;
        private readonly Collider2D[] _overlapBuffer = new Collider2D[8];

        private void Awake()
        {
            _rb = GetComponent<Rigidbody2D>();
            _col = GetComponent<BoxCollider2D>();
            if (spriteRenderer == null)
                spriteRenderer = GetComponent<SpriteRenderer>();

            _rb.freezeRotation = true;
            _rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            _rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        }

        private void Start()
        {
            if (playtestManager == null)
            {
#if UNITY_2023_1_OR_NEWER
                playtestManager = FindFirstObjectByType<PlatformerPlaytestManager>();
#else
                playtestManager = FindObjectOfType<PlatformerPlaytestManager>();
#endif
            }

            ApplyCalibratedPhysics();
        }

        public void ApplyCalibratedPhysics()
        {
            if (_rb == null) _rb = GetComponent<Rigidbody2D>();
            _rb.gravityScale = gravityScale;

            if (!syncPhysicsWithHeuristics || playtestManager == null || playtestManager.controller == null)
                return;

            var hw = playtestManager.controller.heuristicWeights;
            if (hw == null) return;

            float g = Mathf.Abs(Physics2D.gravity.y) * Mathf.Max(0.5f, gravityScale);
            // Margen de 0.35 tiles para superar cómodamente plataformas de altura maxJumpHeight
            float targetHeight = hw.maxJumpHeight + 0.35f;
            jumpVelocity = Mathf.Sqrt(2f * g * targetHeight);

            float airTime = (2f * jumpVelocity) / Mathf.Max(0.1f, g);
            moveSpeed = Mathf.Clamp((hw.maxJumpDistance + 0.4f) / Mathf.Max(0.25f, airTime), 5.2f, 11.5f);
        }

        public void TeleportToSpawn(Vector3 worldPos)
        {
            transform.position = worldPos;
            SetVelocity(Vector2.zero);
            _coyoteTimer = 0f;
            _jumpBufferTimer = 0f;
            SetPlatformDropThrough(false);
        }

        private void Update()
        {
            if (!Application.isPlaying) return;

            if (GetRestartPressed() && playtestManager != null)
            {
                playtestManager.ResetPlaySession();
                return;
            }

            if (playtestManager != null && playtestManager.levelCompleted)
            {
                _moveInput = 0f;
                return;
            }

            _moveInput = GetHorizontalInput();

            if (spriteRenderer != null && Mathf.Abs(_moveInput) > 0.05f)
                spriteRenderer.flipX = _moveInput < 0f;

            // Coyote time y buffer de salto
            _isGrounded = CheckGrounded();
            if (_isGrounded)
                _coyoteTimer = coyoteTime;
            else
                _coyoteTimer -= Time.deltaTime;

            if (GetJumpPressed())
                _jumpBufferTimer = jumpBufferTime;
            else
                _jumpBufferTimer -= Time.deltaTime;

            // Salto normal o bajar desde plataforma one-way
            if (_jumpBufferTimer > 0f && _coyoteTimer > 0f)
            {
                if (GetDownHeld())
                {
                    StartDropThrough();
                }
                else
                {
                    Vector2 vel = GetVelocity();
                    vel.y = jumpVelocity;
                    SetVelocity(vel);
                }
                _jumpBufferTimer = 0f;
                _coyoteTimer = 0f;
            }
            else if (_isGrounded && GetDownPressed())
            {
                StartDropThrough();
            }

            // Altura de salto variable al soltar el botón
            if (GetJumpReleased())
            {
                Vector2 vel = GetVelocity();
                if (vel.y > 0f)
                {
                    vel.y *= jumpCutMultiplier;
                    SetVelocity(vel);
                }
            }

            if (_dropThroughTimer > 0f)
            {
                _dropThroughTimer -= Time.deltaTime;
                if (_dropThroughTimer <= 0f)
                    SetPlatformDropThrough(false);
            }

            CheckTileInteractions();
        }

        private void FixedUpdate()
        {
            if (!Application.isPlaying) return;

            Vector2 vel = GetVelocity();
            vel.x = _moveInput * moveSpeed;

            // Limitar velocidad máxima de caída para evitar atravesar tiles delgados
            if (vel.y < -22f) vel.y = -22f;

            SetVelocity(vel);
        }

        private bool CheckGrounded()
        {
            Bounds b = _col.bounds;
            Vector2 boxCenter = new Vector2(b.center.x, b.min.y - 0.04f);
            Vector2 boxSize = new Vector2(b.size.x * 0.85f, 0.10f);

            int count = Physics2D.OverlapBoxNonAlloc(boxCenter, boxSize, 0f, _overlapBuffer);
            for (int i = 0; i < count; i++)
            {
                var hit = _overlapBuffer[i];
                if (hit != null && hit != _col && !hit.isTrigger)
                    return true;
            }
            return false;
        }

        private void StartDropThrough()
        {
            var platCol = playtestManager != null ? playtestManager.GetPlatformTilemapCollider() : null;
            if (platCol == null) return;
            SetPlatformDropThrough(true);
            _dropThroughTimer = 0.25f;
        }

        private void SetPlatformDropThrough(bool ignore)
        {
            var platCol = playtestManager != null ? playtestManager.GetPlatformTilemapCollider() : null;
            if (platCol != null && _col != null)
                Physics2D.IgnoreCollision(_col, platCol, ignore);
        }

        private void CheckTileInteractions()
        {
            if (playtestManager == null || playtestManager.controller == null || playtestManager.controller.targetTilemap == null)
                return;

            // Caída al vacío
            if (transform.position.y < fallOutMarginY)
            {
                playtestManager.RegisterDeathAndRespawn();
                return;
            }

            var tm = playtestManager.controller.targetTilemap;
            Bounds b = _col.bounds;
            Vector3Int minCell = tm.WorldToCell(new Vector3(b.min.x + 0.08f, b.min.y + 0.08f, 0f));
            Vector3Int maxCell = tm.WorldToCell(new Vector3(b.max.x - 0.08f, b.max.y - 0.08f, 0f));

            for (int x = minCell.x; x <= maxCell.x; x++)
            {
                for (int y = minCell.y; y <= maxCell.y; y++)
                {
                    var c = new Vector2Int(x, y);
                    if (playtestManager.IsHazardAtCell(c))
                    {
                        playtestManager.RegisterDeathAndRespawn();
                        return;
                    }
                    playtestManager.TryCollectCoinAtCell(c);
                }
            }

            Vector3Int centerCell = tm.WorldToCell(b.center);
            playtestManager.CheckGoalReached(new Vector2Int(centerCell.x, centerCell.y));
        }

        // =========================================================================
        // COMPATIBILIDAD UNITY 2022.3 / UNITY 6 (Physics2D & Input System)
        // =========================================================================
        private Vector2 GetVelocity()
        {
#if UNITY_6000_0_OR_NEWER
            return _rb.linearVelocity;
#else
            return _rb.velocity;
#endif
        }

        private void SetVelocity(Vector2 v)
        {
#if UNITY_6000_0_OR_NEWER
            _rb.linearVelocity = v;
#else
            _rb.velocity = v;
#endif
        }

        private float GetHorizontalInput()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                float dir = 0f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) dir -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) dir += 1f;
                return dir;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            float legacy = 0f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) legacy -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) legacy += 1f;
            return legacy;
#else
            return 0f;
#endif
        }

        private bool GetJumpPressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
                return kb.spaceKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow);
#else
            return false;
#endif
        }

        private bool GetJumpReleased()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
                return kb.spaceKey.wasReleasedThisFrame || kb.wKey.wasReleasedThisFrame || kb.upArrowKey.wasReleasedThisFrame;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyUp(KeyCode.Space) || Input.GetKeyUp(KeyCode.W) || Input.GetKeyUp(KeyCode.UpArrow);
#else
            return false;
#endif
        }

        private bool GetDownHeld()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
                return kb.sKey.isPressed || kb.downArrowKey.isPressed;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow);
#else
            return false;
#endif
        }

        private bool GetDownPressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
                return kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow);
#else
            return false;
#endif
        }

        private bool GetRestartPressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
                return kb.rKey.wasPressedThisFrame;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(KeyCode.R);
#else
            return false;
#endif
        }
    }
}
