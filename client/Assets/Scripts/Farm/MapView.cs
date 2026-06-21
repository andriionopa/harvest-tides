using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace FarmGame.Farm
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider))]
    public class MapView : MonoBehaviour
    {
        [SerializeField] private string textureResourcePath = "Map/map_ready";
        [SerializeField] private float scrollZoomSpeed = 0.1f;
        [SerializeField] private float pinchZoomSpeed = 0.005f;
        [SerializeField] private float maxZoomInFraction = 0.35f;
        [SerializeField] private float tapDragThreshold = 10f;
        [SerializeField] private string saucerSceneName = "Saucery";
        [SerializeField] private Rect saucerZone = new(0.40f, 0.42f, 0.20f, 0.18f);
        [SerializeField] private string fieldSceneName = "Field";
        [SerializeField] private Rect fieldZone = new(0.307f, 0.665f, 0.144f, 0.117f);
        [SerializeField] private string storageSceneName = "Storage";
        [SerializeField] private Rect storageZone = new(0.188f, 0.442f, 0.088f, 0.122f);
        [SerializeField] private string fairSceneName = "Fair";
        [SerializeField] private Rect fairZone = new(0.585f, 0.262f, 0.160f, 0.150f);
        [SerializeField] private string farmSceneName = "Farm";
        [SerializeField] private Rect farmZone = new(0.06f, 0.50f, 0.22f, 0.22f);
        [SerializeField] private Vector2 farmCenterUv = new(0.105f, 0.586f);
        [SerializeField] private float farmTapRadiusUv = 0.085f;

        [Header("Boats")]
        [SerializeField] private string boatSpritePath = "Map/Boats/ship_sail";
        [SerializeField] private Vector2 boatUv = new(0.8705f, 0.2033f);

        [Header("Water Animation")]
        [SerializeField, Range(0.5f, 6f)] private float waterTolerance = 3.28f;
        [SerializeField] private float waveScale = 30f;
        [SerializeField] private float waveSpeed = 0.6f;
        [SerializeField, Range(0f, 1f)] private float waveStrength = 0.346f;
        [SerializeField, Range(0f, 1f)] private float waterSparkle = 0.636f;

        private Camera _camera;
        private MapCrops _crops;
        private MeshCollider _collider;
        private Material _waterMaterial;
        private float _mapWidth = 1f;
        private float _mapHeight = 1f;
        private float _coverSize = 1f;
        private float _minSize = 0.35f;
        private Vector2 _lastPanPosition;
        private Vector2 _pointerDownPosition;
        private bool _dragged;
        private float _lastPinchDistance;

        private void Awake()
        {
            var texture = Resources.Load<Texture2D>(textureResourcePath);
            BuildMapQuad(texture);
            _collider = GetComponent<MeshCollider>();
            _camera = Camera.main;
            ConfigureCamera();
            EnsureHud();
            EnsureCrops();
            EnsureBoat(texture);
        }

        private void EnsureBoat(Texture2D mapTexture)
        {
            if (mapTexture == null) return;
            var boatTexture = Resources.Load<Texture2D>(boatSpritePath);
            if (boatTexture == null) return;

            var sprite = Sprite.Create(
                boatTexture,
                new Rect(0f, 0f, boatTexture.width, boatTexture.height),
                new Vector2(0.5f, 0.5f),
                mapTexture.height);

            var go = new GameObject("Boat_Sail");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(
                (boatUv.x - 0.5f) * _mapWidth,
                (boatUv.y - 0.5f) * _mapHeight,
                -0.02f);

            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = 12;
            go.AddComponent<WaterBob>();
        }

        private static void EnsureHud()
        {
            if (FindFirstObjectByType<MainHud>() == null)
                new GameObject("MainHud").AddComponent<MainHud>();
        }

        private void EnsureCrops()
        {
            var go = new GameObject("MapCrops");
            go.transform.SetParent(transform, false);
            _crops = go.AddComponent<MapCrops>();
            _crops.Configure(_mapWidth, _mapHeight);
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

            var waterShader = Shader.Find("Farm/MapWater");
            var material = new Material(waterShader != null ? waterShader : Shader.Find("Unlit/Texture"))
            {
                mainTexture = texture,
            };
            if (waterShader != null)
            {
                _waterMaterial = material;
                ApplyWaterParams();
            }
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

        private void ApplyWaterParams()
        {
            if (_waterMaterial == null) return;
            _waterMaterial.SetFloat("_WaterTolerance", waterTolerance);
            _waterMaterial.SetFloat("_WaveScale", waveScale);
            _waterMaterial.SetFloat("_WaveSpeed", waveSpeed);
            _waterMaterial.SetFloat("_WaveStrength", waveStrength);
            _waterMaterial.SetFloat("_Sparkle", waterSparkle);
        }

        private void Update()
        {
            if (_camera == null) return;
            ApplyWaterParams();
            RecalculateZoomLimits();

            if (PointerOverUi()) return;

            if (Input.touchCount >= 2) HandlePinch();
            else if (Input.touchCount == 1) HandleTouch();
            else HandleMouse();
        }

        private static bool PointerOverUi()
        {
            var es = EventSystem.current;
            if (es == null) return false;
            return Input.touchCount > 0
                ? es.IsPointerOverGameObject(Input.GetTouch(0).fingerId)
                : es.IsPointerOverGameObject();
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

            if (Input.GetMouseButtonDown(0))
            {
                _pointerDownPosition = Input.mousePosition;
                _lastPanPosition = Input.mousePosition;
                _dragged = false;
            }
            else if (Input.GetMouseButton(0))
            {
                Vector2 current = Input.mousePosition;
                if (((Vector2)Input.mousePosition - _pointerDownPosition).magnitude > tapDragThreshold) _dragged = true;
                ApplyPan(current - _lastPanPosition);
                _lastPanPosition = current;
            }
            else if (Input.GetMouseButtonUp(0) && !_dragged)
            {
                HandleTap(Input.mousePosition);
            }
        }

        private void HandleTouch()
        {
            var touch = Input.GetTouch(0);
            switch (touch.phase)
            {
                case TouchPhase.Began:
                    _pointerDownPosition = touch.position;
                    _dragged = false;
                    break;
                case TouchPhase.Moved:
                    if ((touch.position - _pointerDownPosition).magnitude > tapDragThreshold) _dragged = true;
                    ApplyPan(touch.deltaPosition);
                    break;
                case TouchPhase.Ended when !_dragged:
                    HandleTap(touch.position);
                    break;
            }
        }

        private void HandleTap(Vector2 screenPosition)
        {
            var ray = _camera.ScreenPointToRay(screenPosition);
            if (!Physics.Raycast(ray, out var hit, 100f) || hit.collider != _collider) return;

            var uv = hit.textureCoord;
            Debug.Log($"[Map] tap UV = ({uv.x:F3}, {uv.y:F3})");
            if (_crops != null && _crops.HandleTap(uv)) return;
            if (fieldZone.Contains(uv))
            {
                FieldView.TargetFieldId = null;
                SceneManager.LoadScene(fieldSceneName);
            }
            else if (saucerZone.Contains(uv)) SceneManager.LoadScene(saucerSceneName);
            else if (storageZone.Contains(uv)) SceneManager.LoadScene(storageSceneName);
            else if (fairZone.Contains(uv)) SceneManager.LoadScene(fairSceneName);
            else if (IsFarmTap(uv)) SceneManager.LoadScene(farmSceneName);
        }

        private bool IsFarmTap(Vector2 uv) =>
            farmZone.Contains(uv) || Vector2.Distance(uv, farmCenterUv) <= farmTapRadiusUv;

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
