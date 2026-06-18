using UnityEngine;
using UnityEngine.SceneManagement;

namespace FarmGame.Farm
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class SauceryView : MonoBehaviour
    {
        [SerializeField] private string textureResourcePath = "Saucery/saucery";
        [SerializeField] private string machineId = "sauce_maker";
        [SerializeField] private string mapSceneName = "Map";

        private Camera _camera;
        private float _width = 1f;
        private float _height = 1f;

        private void Awake()
        {
            var texture = Resources.Load<Texture2D>(textureResourcePath);
            BuildBackground(texture);
            _camera = Camera.main;
            ConfigureCamera();
            gameObject.AddComponent<MachinePanel>().Open(machineId);
        }

        private void BuildBackground(Texture2D texture)
        {
            _height = 1f;
            _width = texture != null ? (float)texture.width / texture.height : 1f;
            var hx = _width * 0.5f;
            var hy = _height * 0.5f;

            var mesh = new Mesh { name = "SauceryQuad" };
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
            FitToScreen();
        }

        private void LateUpdate() => FitToScreen();

        private void FitToScreen()
        {
            if (_camera == null) return;
            _camera.orthographicSize = Mathf.Min(_height * 0.5f, _width * 0.5f / _camera.aspect);
        }

        private void OnGUI()
        {
            var scale = Screen.height / 720f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            var rect = new Rect(Screen.width / scale - 154f, 14f, 140f, 44f);
            if (GUI.Button(rect, "← Карта")) SceneManager.LoadScene(mapSceneName);
        }
    }
}
