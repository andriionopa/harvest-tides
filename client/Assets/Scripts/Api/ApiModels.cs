// DTO-моделі відповідей Rust-сервера.
// Імена полів навмисно snake_case — 1-в-1 як у JSON API, без мапінгу.

using System;
using System.Collections.Generic;

namespace FarmGame.Api
{
    [Serializable]
    public class PlayerState
    {
        public string id;
        public long coins;
        public long leaves;
        public long lifetime_leaves;
        public int parts;
        public int plots_owned;
        public int company_level;
        public int puzzle_level;
        public string brand_name;
        public string brand_set_at;
    }

    [Serializable]
    public class GuestLoginResponse
    {
        public string token;
        public bool is_new_player;
        public PlayerState player;
    }

    // ---------- Конфіг ----------

    [Serializable]
    public class Crop
    {
        public string id;
        public string name_uk;
        public int unlock_company_level;
        public long seed_cost_coins;
        public long grow_time_sec;
        public int yield;
        public long raw_sell_price_coins;
    }

    [Serializable]
    public class Product
    {
        public string id;
        public string name_uk;
        public string machine_id;
        public int unlock_company_level;
        public Dictionary<string, int> inputs;
        public long craft_time_sec;
        public long sell_price_coins;
        public long reputation_leaves;
    }

    [Serializable]
    public class MachineLevel
    {
        public int level;
        public long upgrade_cost_leaves;
        public double craft_time_multiplier;
        public double premium_chance;
    }

    [Serializable]
    public class Machine
    {
        public string id;
        public string name_uk;
        public int unlock_company_level;
        public long build_cost_coins;
        public int build_cost_parts;
        public List<MachineLevel> levels;
    }

    [Serializable]
    public class CompanyLevel
    {
        public int level;
        public long lifetime_leaves_required;
    }

    [Serializable]
    public class PlotPrice
    {
        public int index;
        public long cost_coins;
    }

    [Serializable]
    public class StartingState
    {
        public long coins;
        public long leaves;
        public int parts;
        public int plots_owned;
    }

    [Serializable]
    public class RewardFormula
    {
        public long base_coins;
        public long coins_per_level;
        public Dictionary<string, double> star_multipliers;
    }

    [Serializable]
    public class DropEntry
    {
        public string item;
        public double chance;
        public int amount;
    }

    [Serializable]
    public class DropTable
    {
        public List<int> level_range;
        public List<DropEntry> drops;
    }

    [Serializable]
    public class Trend
    {
        public string id;
        public string name_uk;
        public string product_id;
    }

    [Serializable]
    public class Region
    {
        public string id;
        public string name_uk;
        public long unlock_cost_leaves;
        public List<string> crops;
    }

    [Serializable]
    public class RewardTier
    {
        public long min_points;
        public long leaves;
        public long coins;
    }

    [Serializable]
    public class GameConfig
    {
        public CropsSection crops;
        public ProductsSection products;
        public MachinesSection machines;
        public ProgressionSection progression;
        public PuzzlesSection puzzles;
        public TrendsSection trends;
        public RegionsSection regions;
        public FairsSection fairs;
        public BrandSection brand;

        [Serializable]
        public class CropsSection { public List<Crop> crops; }

        [Serializable]
        public class ProductsSection
        {
            public double premium_price_multiplier;
            public List<Product> products;
        }

        [Serializable]
        public class MachinesSection { public List<Machine> machines; }

        [Serializable]
        public class ProgressionSection
        {
            public List<CompanyLevel> company_levels;
            public List<PlotPrice> plots;
            public StartingState starting_state;
        }

        [Serializable]
        public class PuzzlesSection
        {
            public RewardFormula reward_formula;
            public List<DropTable> drop_tables;
        }

        [Serializable]
        public class TrendsSection
        {
            public int rotation_days;
            public double multiplier;
            public List<Trend> trends;
        }

        [Serializable]
        public class RegionsSection { public List<Region> regions; }

        [Serializable]
        public class FairsSection
        {
            public int cycle_days;
            public List<RewardTier> reward_tiers;
        }

        [Serializable]
        public class BrandSection
        {
            public long rename_cost_leaves;
            public int rename_cooldown_days;
        }

        public Crop FindCrop(string id) => crops.crops.Find(c => c.id == id);
        public Product FindProduct(string id) => products.products.Find(p => p.id == id);
        public Machine FindMachine(string id) => machines.machines.Find(m => m.id == id);
    }

    [Serializable]
    public class ConfigResponse
    {
        public string version;
        public GameConfig config;
    }

    [Serializable]
    public class ConfigVersionResponse
    {
        public string version;
    }

    // ---------- Ферма ----------

    [Serializable]
    public class BedView
    {
        public int bed_index;
        public string crop_id;
        public string planted_at;
        public string ready_at;
        public bool is_ready;
        public long seconds_remaining;
    }

    [Serializable]
    public class FieldState
    {
        public string field_id;
        public string name_uk;
        public string crop_id;
        public float[] map_uv;
        public int beds_total;
        public long unlock_cost_coins;
        public int unlock_company_level;
        public bool owned;
        public List<BedView> beds;
    }

    [Serializable]
    public class FarmResponse
    {
        public PlayerState player;
        public List<FieldState> fields;
        public Dictionary<string, long> inventory;
    }

    [Serializable]
    public class PlantResponse
    {
        public PlayerState player;
        public string field_id;
        public int bed_index;
        public string crop_id;
        public string ready_at;
        public long grow_time_sec;
        public bool seed_from_inventory;
    }

    [Serializable]
    public class HarvestResponse
    {
        public string field_id;
        public int bed_index;
        public string crop_id;
        public int gained;
        public long inventory_amount;
    }

    [Serializable]
    public class SellResponse
    {
        public PlayerState player;
        public string item_id;
        public long amount_sold;
        public long coins_gained;
        public long leaves_gained;
        public bool trend_bonus;
        public bool level_up;
        public int company_level;
    }

    [Serializable]
    public class BuyFieldResponse
    {
        public PlayerState player;
        public string field_id;
        public long cost_coins;
    }

    // ---------- Машини і крафт ----------

    [Serializable]
    public class MachineView
    {
        public string machine_id;
        public string name_uk;
        public bool owned;
        public int? level;
        public int unlock_company_level;
        public long build_cost_coins;
        public int build_cost_parts;
    }

    [Serializable]
    public class MachinesResponse
    {
        public PlayerState player;
        public List<MachineView> machines;
    }

    [Serializable]
    public class CraftJobView
    {
        public string machine_id;
        public string product_id;
        public string started_at;
        public string ready_at;
        public bool is_ready;
        public long seconds_remaining;
    }

    [Serializable]
    public class CraftJobsResponse
    {
        public List<CraftJobView> jobs;
    }

    [Serializable]
    public class StartCraftResponse
    {
        public string machine_id;
        public string product_id;
        public long craft_time_sec;
        public string ready_at;
    }

    [Serializable]
    public class CollectCraftResponse
    {
        public string machine_id;
        public string product_id;
        public bool premium;
        public string item_id;
        public long inventory_amount;
    }

    // ---------- Головоломки ----------

    [Serializable]
    public class PuzzleDrop
    {
        public string item;
        public long amount;
    }

    [Serializable]
    public class PuzzleGoal
    {
        public int fruit;
        public int amount;
    }

    [Serializable]
    public class PuzzleStartResponse
    {
        public string session_id;
        public long seed;
        public int level;
        public int move_limit;
        public List<PuzzleGoal> goals;
    }

    [Serializable]
    public class PuzzleCompleteResponse
    {
        public bool won;
        public PlayerState player;
        public int level;
        public int stars;
        public bool is_first_completion;
        public long coins_gained;
        public List<PuzzleDrop> drops;
    }

    [Serializable]
    public class NinjaStartResponse
    {
        public string session_id;
        public long seed;
        public int spawn_count;
        public int bomb_per_mille;
        public int fruit_count;
        public int win_score;
    }

    [Serializable]
    public class NinjaCompleteResponse
    {
        public bool won;
        public PlayerState player;
        public int score;
        public int win_score;
        public long coins_gained;
    }

    [Serializable]
    public class RecipeStartResponse
    {
        public string session_id;
        public long seed;
        public int fruit_count;
        public List<PuzzleGoal> goals;
        public List<int> bag;
    }

    [Serializable]
    public class RecipeCompleteResponse
    {
        public bool won;
        public PlayerState player;
        public long coins_gained;
    }

    // ---------- Тренди, регіони, ярмарок ----------

    [Serializable]
    public class ActiveTrend
    {
        public string id;
        public string name_uk;
        public string product_id;
        public string started_at;
        public string ends_at;
        public long seconds_remaining;
    }

    [Serializable]
    public class TrendsResponse
    {
        public double multiplier;
        public ActiveTrend active;
        public ActiveTrend next;
    }

    [Serializable]
    public class RegionView
    {
        public string region_id;
        public string name_uk;
        public long unlock_cost_leaves;
        public List<string> crops;
        public bool owned;
    }

    [Serializable]
    public class RegionsResponse
    {
        public List<RegionView> regions;
    }

    [Serializable]
    public class FairLeaderboardEntry
    {
        public string brand_name;
        public long points;
    }

    [Serializable]
    public class FairUnclaimedPeriod
    {
        public long period;
        public long points;
    }

    [Serializable]
    public class FairResponse
    {
        public long period;
        public string started_at;
        public string ends_at;
        public long seconds_remaining;
        public long my_points;
        public List<FairLeaderboardEntry> leaderboard;
        public List<RewardTier> reward_tiers;
        public List<FairUnclaimedPeriod> unclaimed_periods;
    }

    [Serializable]
    public class ContributeResponse
    {
        public long period;
        public long points_gained;
        public long total_points;
        public RewardTier current_tier;
    }

    [Serializable]
    public class ClaimResponse
    {
        public PlayerState player;
        public long period;
        public long points;
        public long reward_coins;
        public long reward_leaves;
        public bool level_up;
    }
}
