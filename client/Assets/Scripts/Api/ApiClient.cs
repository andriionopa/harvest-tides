using System;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Networking;

namespace FarmGame.Api
{
    /// Помилка API: сервер відповів 4xx/5xx, Message — текст з поля "error".
    public class ApiException : Exception
    {
        public long StatusCode { get; }

        public ApiException(long statusCode, string message) : base(message)
        {
            StatusCode = statusCode;
        }
    }

    [Serializable]
    internal class ErrorResponse
    {
        public string error;
    }

    public class ApiClient
    {
        private readonly string _baseUrl;
        public string Token { get; set; }

        public ApiClient(string baseUrl)
        {
            _baseUrl = baseUrl.TrimEnd('/');
        }

        // ---------- Авторизація і профіль ----------

        public Awaitable<GuestLoginResponse> GuestLogin(string deviceId) =>
            Send<GuestLoginResponse>("POST", "/v1/auth/guest", new { device_id = deviceId });

        public Awaitable<PlayerState> GetMe() =>
            Send<PlayerState>("GET", "/v1/player/me");

        public Awaitable<PlayerState> SetBrand(string brandName) =>
            Send<PlayerState>("PATCH", "/v1/player/brand", new { brand_name = brandName });

        // ---------- Конфіг ----------

        public Awaitable<ConfigVersionResponse> GetConfigVersion() =>
            Send<ConfigVersionResponse>("GET", "/v1/config/version");

        public Awaitable<ConfigResponse> GetConfig() =>
            Send<ConfigResponse>("GET", "/v1/config");

        // ---------- Ферма ----------

        public Awaitable<FarmResponse> GetFarm() =>
            Send<FarmResponse>("GET", "/v1/farm");

        public Awaitable<PlantResponse> Plant(string fieldId, int bedIndex) =>
            Send<PlantResponse>("POST", "/v1/farm/plant", new { field_id = fieldId, bed_index = bedIndex });

        public Awaitable<HarvestResponse> Harvest(string fieldId, int bedIndex) =>
            Send<HarvestResponse>("POST", "/v1/farm/harvest", new { field_id = fieldId, bed_index = bedIndex });

        public Awaitable<SellResponse> Sell(string itemId, long amount) =>
            Send<SellResponse>("POST", "/v1/sell", new { item_id = itemId, amount });

        public Awaitable<BuyFieldResponse> BuyField(string fieldId) =>
            Send<BuyFieldResponse>("POST", "/v1/fields/buy", new { field_id = fieldId });

        // ---------- Машини і крафт ----------

        public Awaitable<MachinesResponse> GetMachines() =>
            Send<MachinesResponse>("GET", "/v1/machines");

        public Awaitable<MachinesResponse> BuildMachine(string machineId) =>
            Send<MachinesResponse>("POST", "/v1/machines/build", new { machine_id = machineId });

        public Awaitable<MachinesResponse> UpgradeMachine(string machineId) =>
            Send<MachinesResponse>("POST", "/v1/machines/upgrade", new { machine_id = machineId });

        public Awaitable<CraftJobsResponse> GetCraftJobs() =>
            Send<CraftJobsResponse>("GET", "/v1/craft");

        public Awaitable<StartCraftResponse> StartCraft(string productId) =>
            Send<StartCraftResponse>("POST", "/v1/craft/start", new { product_id = productId });

        public Awaitable<CollectCraftResponse> CollectCraft(string machineId) =>
            Send<CollectCraftResponse>("POST", "/v1/craft/collect", new { machine_id = machineId });

        // ---------- Головоломки ----------

        public Awaitable<PuzzleStartResponse> StartPuzzle(int level) =>
            Send<PuzzleStartResponse>("POST", "/v1/puzzles/start", new { level });

        public Awaitable<PuzzleCompleteResponse> CompletePuzzle(string sessionId, object moves) =>
            Send<PuzzleCompleteResponse>("POST", "/v1/puzzles/complete", new { session_id = sessionId, moves });

        public Awaitable<NinjaStartResponse> StartNinja() =>
            Send<NinjaStartResponse>("POST", "/v1/ninja/start");

        public Awaitable<NinjaCompleteResponse> CompleteNinja(string sessionId, object sliced) =>
            Send<NinjaCompleteResponse>("POST", "/v1/ninja/complete", new { session_id = sessionId, sliced });

        public Awaitable<RecipeStartResponse> StartRecipe() =>
            Send<RecipeStartResponse>("POST", "/v1/recipe/start");

        public Awaitable<RecipeCompleteResponse> CompleteRecipe(string sessionId, object collected) =>
            Send<RecipeCompleteResponse>("POST", "/v1/recipe/complete", new { session_id = sessionId, collected });

        // ---------- Тренди, регіони, ярмарок ----------

        public Awaitable<TrendsResponse> GetTrends() =>
            Send<TrendsResponse>("GET", "/v1/trends");

        public Awaitable<RegionsResponse> GetRegions() =>
            Send<RegionsResponse>("GET", "/v1/regions");

        public Awaitable<ContributeResponse> FairContribute(string itemId, long amount) =>
            Send<ContributeResponse>("POST", "/v1/fair/contribute", new { item_id = itemId, amount });

        public Awaitable<FairResponse> GetFair() =>
            Send<FairResponse>("GET", "/v1/fair");

        public Awaitable<ClaimResponse> FairClaim(long period) =>
            Send<ClaimResponse>("POST", "/v1/fair/claim", new { period });

        // ---------- Транспорт ----------

        private async Awaitable<T> Send<T>(string method, string path, object body = null)
        {
            using var request = new UnityWebRequest(_baseUrl + path, method);
            request.downloadHandler = new DownloadHandlerBuffer();

            if (body != null)
            {
                var json = JsonConvert.SerializeObject(body);
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                request.SetRequestHeader("Content-Type", "application/json");
            }
            if (!string.IsNullOrEmpty(Token))
            {
                request.SetRequestHeader("Authorization", "Bearer " + Token);
            }

            await request.SendWebRequest();

            var text = request.downloadHandler.text;
            if (request.result != UnityWebRequest.Result.Success)
            {
                var message = $"мережа: {request.error}";
                if (!string.IsNullOrEmpty(text))
                {
                    try
                    {
                        var parsed = JsonConvert.DeserializeObject<ErrorResponse>(text);
                        if (!string.IsNullOrEmpty(parsed?.error)) message = parsed.error;
                    }
                    catch
                    {
                        // тіло не JSON (напр. 429 від rate limiter) — лишаємо request.error
                    }
                }
                throw new ApiException(request.responseCode, message);
            }

            return JsonConvert.DeserializeObject<T>(text);
        }
    }
}
