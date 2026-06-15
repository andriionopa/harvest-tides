using UnityEngine;

namespace FarmGame.Farm
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider))]
    public class MapView : MonoBehaviour
    {
        [SerializeField] private string textureResourcePath = "Map/map_ready";
        [SerializeField] private float scrollZoomSpeed = 0.1f;
        [SerializeField] private float pinchZoomSpeed = 0.005f;
        [SerializeField] private float maxZoomInFraction = 0.35f;

        private Camera _camera;
        private float _mapWidth = 1f;
        private float _mapHeight = 1f;
        private float _coverSize = 1f;
        private float _minSize = 0.35f;
        private Vector2 _lastPanPosition;
        private float _lastPinchDistance;

        private void Awake()
        {
            var texture = Resources.Load<Texture2D>(textureResourcePath);
            BuildMapQuad(texture);
            _camera = Camera.main;
            ConfigureCamera();
        }

        private void BuildMapQuad(Texture2D texture)
        {
            _mapHeight = 1f;
            _mapWidth = texture != null ? (float)texture.width / texture.height : 1f;
            var hx = _mapWidth * 0.5f;
            var hy = _mapHeight * 0.5f;

            var mesh = new Mesh { name = "MapQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-hx, -hy, 0f),
                new Vector3(hx, -hy, 0f),
                new Vector3(hx, hy, 0f),
                new Vector3(-hx, hy, 0f),
            };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            GetComponent<MeshFilter>().mesh = mesh;
            GetComponent<MeshCollider>().sharedMesh = mesh;

            var material = new Material(Shader.Find("Unlit/Texture")) { mainTexture = texture };
            GetComponent<MeshRenderer>().material = material;

            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        }

        private void ConfigureCamera()
        {
            if (_camera == null) return;
            _camera.orthographic = true;
            _camera.transform.SetPositionAndRotation(new Vector3(0f, 0f, -10f), Quaternion.identity);
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0.07f, 0.07f, 0.08f);
            RecalculateZoomLimits();
            _camera.orthographicSize = _coverSize;
            ClampPosition();
        }

        private void Update()
        {
            if (_camera == null) return;
            RecalculateZoomLimits();

            if (Input.touchCount >= 2) HandlePinch();
            else if (Input.touchCount == 1) HandleTouchPan();
            else HandleMouse();
        }

        private void RecalculateZoomLimits()
        {
            _coverSize = Mathf.Min(_mapHeight * 0.5f, _mapWidth * 0.5f / _camera.aspect);
            _minSize = _coverSize * maxZoomInFraction;
            _camera.orthographicSize = Mathf.Clamp(_camera.orthographicSize, _minSize, _coverSize);
        }

        private void HandleMouse()
        {
            var scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) > 0.001f) ApplyZoom(1f - scroll * scrollZoomSpeed);

            if (Input.GetMouseButtonDown(0)) _lastPanPosition = Input.mousePosition;
            else if (Input.GetMouseButton(0))
            {
                Vector2 current = Input.mousePosition;
                ApplyPan(current - _lastPanPosition);
                _lastPanPosition = current;
            }
        }

        private void HandleTouchPan()
        {
            var touch = Input.GetTouch(0);
            if (touch.phase == TouchPhase.Moved) ApplyPan(touch.deltaPosition);
        }

        private void HandlePinch()
        {
            var a = Input.GetTouch(0);
            var b = Input.GetTouch(1);
            var distance = Vector2.Distance(a.position, b.position);

            if (a.phase == TouchPhase.Began || b.phase == TouchPhase.Began)
            {
                _lastPinchDistance = distance;
                return;
            }

            var delta = distance - _lastPinchDistance;
            if (Mathf.Abs(delta) > 0.001f) ApplyZoom(1f - delta * pinchZoomSpeed);
            _lastPinchDistance = distance;
        }

        private void ApplyZoom(float factor)
        {
            _camera.orthographicSize = Mathf.Clamp(_camera.orthographicSize * factor, _minSize, _coverSize);
            ClampPosition();
        }

        private void ApplyPan(Vector2 screenDelta)
        {
            var worldPerPixel = _camera.orthographicSize * 2f / Screen.height;
            _camera.transform.position += new Vector3(-screenDelta.x * worldPerPixel, -screenDelta.y * worldPerPixel, 0f);
            ClampPosition();
        }

        private void ClampPosition()
        {
            var halfViewHeight = _camera.orthographicSize;
            var halfViewWidth = halfViewHeight * _camera.aspect;
            var maxX = Mathf.Max(0f, _mapWidth * 0.5f - halfViewWidth);
            var maxY = Mathf.Max(0f, _mapHeight * 0.5f - halfViewHeight);

            var pos = _camera.transform.position;
            pos.x = Mathf.Clamp(pos.x, -maxX, maxX);
            pos.y = Mathf.Clamp(pos.y, -maxY, maxY);
            _camera.transform.position = pos;
        }
    }
}
