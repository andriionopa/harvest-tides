using FarmGame.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace FarmGame.Farm
{
    public static class MiniGameLauncher
    {
        public enum Game { Match3, FruitNinja, Recipe }

        private const string GameSceneName = "MiniGame";
        private const string MapSceneName = "map";

        private static Game _pending;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Subscribe()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        public static void Open(Game game)
        {
            _pending = game;
            SceneManager.LoadScene(GameSceneName);
        }

        public static void ReturnToMap()
        {
            SceneManager.LoadScene(MapSceneName);
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != GameSceneName) return;
            EnsureEventSystem();
            switch (_pending)
            {
                case Game.Match3:
                    Match3Game.Launch((Session.Player?.puzzle_level ?? 0) + 1);
                    break;
                case Game.FruitNinja:
                    FruitNinjaGame.Launch();
                    break;
                case Game.Recipe:
                    RecipeGame.Launch();
                    break;
            }
        }

        private static void EnsureEventSystem()
        {
            if (Object.FindFirstObjectByType<EventSystem>() != null) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }
    }
}
