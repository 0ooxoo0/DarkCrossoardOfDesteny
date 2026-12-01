using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Полётная камера для проверки стриминга: WASD, QE, мышь, ускорение на Shift.</summary>
    public class FlyCameraController : MonoBehaviour
    {
        [Header("Движение")]
        [Tooltip("Скорость полёта, м/с")]
        [SerializeField] private float _moveSpeed = 40f;
        [Tooltip("Множитель скорости при зажатом Shift")]
        [SerializeField] private float _boostMultiplier = 4f;
        [Tooltip("Чувствительность мыши")]
        [SerializeField] private float _lookSensitivity = 2f;
        [Header("Ограничения")]
        [Tooltip("Минимальный угол наклона камеры")]
        [SerializeField] private float _minPitch = -89f;
        [Tooltip("Максимальный угол наклона камеры")]
        [SerializeField] private float _maxPitch = 89f;

        private Transform _cachedTransform;
        private float _yaw;
        private float _pitch;
        private bool _cursorLocked;

        /// <summary>Кэширует Transform: обращение к transform в Update дороже, чем к полю.</summary>
        private void Awake()
        {
            _cachedTransform = transform;
            Vector3 angles = _cachedTransform.eulerAngles;
            _yaw = angles.y;
            // eulerAngles отдаёт 0..360, для пики нужен знаковый диапазон.
            _pitch = angles.x > 180f ? angles.x - 360f : angles.x;
            _pitch = Mathf.Clamp(_pitch, _minPitch, _maxPitch);
            LockCursor(true);
        }

        /// <summary>Освобождает курсор при выключении объекта, иначе редактор остаётся без мыши.</summary>
        private void OnDisable() => LockCursor(false);

        /// <summary>Читает ввод и двигает камеру.</summary>
        private void Update()
        {
            // Escape отпускает курсор, клик по окну возвращает управление мышью.
            if (Input.GetKeyDown(KeyCode.Escape)) LockCursor(false);
            // Клик по UI (панель настроек) не должен забирать курсор в полёт.
            bool overUi = UnityEngine.EventSystems.EventSystem.current != null &&
                          UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject();
            if (!_cursorLocked && Input.GetMouseButtonDown(0) && !overUi) LockCursor(true);

            if (_cursorLocked)
            {
                _yaw += Input.GetAxisRaw("Mouse X") * _lookSensitivity;
                _pitch -= Input.GetAxisRaw("Mouse Y") * _lookSensitivity;
                _pitch = Mathf.Clamp(_pitch, _minPitch, _maxPitch);
                _cachedTransform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            }

            float speed = _moveSpeed;
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) speed *= _boostMultiplier;

            float dt = Time.unscaledDeltaTime;
            Vector3 move = Vector3.zero;
            if (Input.GetKey(KeyCode.W)) move += _cachedTransform.forward;
            if (Input.GetKey(KeyCode.S)) move -= _cachedTransform.forward;
            if (Input.GetKey(KeyCode.D)) move += _cachedTransform.right;
            if (Input.GetKey(KeyCode.A)) move -= _cachedTransform.right;
            if (Input.GetKey(KeyCode.E)) move += Vector3.up;
            if (Input.GetKey(KeyCode.Q)) move -= Vector3.up;

            if (move.sqrMagnitude > 1f) move.Normalize();
            _cachedTransform.position += move * (speed * dt);
        }

        /// <summary>Включает или выключает захват курсора.</summary>
        private void LockCursor(bool locked)
        {
            _cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
