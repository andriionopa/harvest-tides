using UnityEngine;

namespace FarmGame.Core
{
    public static class Util
    {
        /// Перетворює Awaitable<T> на Awaitable, коли результат не потрібен.
        public static async Awaitable Discard<T>(Awaitable<T> call) => await call;

        public static Color CropColor(string cropId) => cropId switch
        {
            "tomato" => new Color(0.86f, 0.20f, 0.15f),
            "apple" => new Color(0.55f, 0.78f, 0.24f),
            "strawberry" => new Color(0.95f, 0.35f, 0.55f),
            "orange" => new Color(0.97f, 0.58f, 0.11f),
            "grape" => new Color(0.55f, 0.27f, 0.68f),
            _ => new Color(0.4f, 0.8f, 0.9f),
        };
    }
}
