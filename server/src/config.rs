use std::collections::HashMap;
use std::path::Path;

use anyhow::{bail, Context, Result};
use serde::{Deserialize, Serialize};

#[derive(Debug, Serialize, Deserialize)]
pub struct Crop {
    pub id: String,
    pub name_uk: String,
    pub unlock_company_level: u32,
    pub seed_cost_coins: u64,
    pub grow_time_sec: u64,
    #[serde(rename = "yield")]
    pub yield_amount: u32,
    pub raw_sell_price_coins: u64,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct CropsFile {
    pub crops: Vec<Crop>,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct Product {
    pub id: String,
    pub name_uk: String,
    pub machine_id: String,
    pub unlock_company_level: u32,
    pub inputs: HashMap<String, u32>,
    pub craft_time_sec: u64,
    pub sell_price_coins: u64,
    pub reputation_leaves: u64,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct ProductsFile {
    pub premium_price_multiplier: f64,
    pub products: Vec<Product>,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct MachineLevel {
    pub level: u32,
    pub upgrade_cost_leaves: u64,
    pub craft_time_multiplier: f64,
    pub premium_chance: f64,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct Machine {
    pub id: String,
    pub name_uk: String,
    pub unlock_company_level: u32,
    pub build_cost_coins: u64,
    pub build_cost_parts: u32,
    pub levels: Vec<MachineLevel>,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct MachinesFile {
    pub machines: Vec<Machine>,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct CompanyLevel {
    pub level: u32,
    pub lifetime_leaves_required: u64,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct Plot {
    pub index: u32,
    pub cost_coins: u64,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct StartingState {
    pub coins: u64,
    pub leaves: u64,
    pub parts: u32,
    pub plots_owned: u32,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct ProgressionFile {
    pub company_levels: Vec<CompanyLevel>,
    pub plots: Vec<Plot>,
    pub starting_state: StartingState,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct RewardFormula {
    pub base_coins: u64,
    pub coins_per_level: u64,
    pub star_multipliers: HashMap<String, f64>,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct Drop {
    pub item: String,
    pub chance: f64,
    pub amount: u32,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct DropTable {
    pub level_range: (u32, u32),
    pub drops: Vec<Drop>,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct PuzzleBoard {
    pub cols: u32,
    pub rows: u32,
    pub fruit_count: u32,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct LevelDesign {
    pub goal_count: u32,
    pub base_amount: u32,
    pub amount_step: u32,
    pub level_amount_mod: u32,
    pub moves_base: u32,
    pub moves_level_mod: u32,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct StarMovesLeft {
    pub three: u32,
    pub two: u32,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct PuzzlesFile {
    pub reward_formula: RewardFormula,
    pub board: PuzzleBoard,
    pub level_design: LevelDesign,
    pub star_moves_left: StarMovesLeft,
    pub session_ttl_secs: i64,
    pub drop_tables: Vec<DropTable>,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct Trend {
    pub id: String,
    pub name_uk: String,
    pub product_id: String,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct TrendsFile {
    pub rotation_days: u32,
    pub multiplier: f64,
    pub trends: Vec<Trend>,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct Field {
    pub id: String,
    pub name_uk: String,
    pub crop_id: String,
    pub map_uv: [f64; 2],
    pub beds: u32,
    pub unlock_cost_coins: u64,
    pub unlock_company_level: u32,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct FieldsFile {
    pub fields: Vec<Field>,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct Region {
    pub id: String,
    pub name_uk: String,
    pub unlock_cost_leaves: u64,
    pub crops: Vec<String>,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct RegionsFile {
    pub regions: Vec<Region>,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct RewardTier {
    pub min_points: u64,
    pub leaves: u64,
    pub coins: u64,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct FairsFile {
    pub cycle_days: u32,
    pub reward_tiers: Vec<RewardTier>,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct FruitNinjaFile {
    pub win_score: u32,
    pub spawn_count: u32,
    pub bomb_per_mille: u32,
    pub fruit_count: u32,
    pub reward_coins: i64,
    pub session_ttl_secs: i64,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct RecipeFile {
    pub goal_count: u32,
    pub min_amount: u32,
    pub max_amount: u32,
    pub slack: u32,
    pub filler_count: u32,
    pub fruit_count: u32,
    pub reward_coins: i64,
    pub session_ttl_secs: i64,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct BrandFile {
    pub rename_cost_leaves: u64,
    pub rename_cooldown_days: u32,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct GameConfig {
    pub crops: CropsFile,
    pub products: ProductsFile,
    pub machines: MachinesFile,
    pub progression: ProgressionFile,
    pub fields: FieldsFile,
    pub puzzles: PuzzlesFile,
    pub fruit_ninja: FruitNinjaFile,
    pub recipe: RecipeFile,
    pub trends: TrendsFile,
    pub regions: RegionsFile,
    pub fairs: FairsFile,
    pub brand: BrandFile,
}

fn load_file<T: for<'de> Deserialize<'de>>(dir: &Path, name: &str) -> Result<T> {
    let path = dir.join(name);
    let raw = std::fs::read_to_string(&path)
        .with_context(|| format!("не вдалося прочитати {}", path.display()))?;
    serde_json::from_str(&raw).with_context(|| format!("помилка парсингу {}", path.display()))
}

impl GameConfig {
    pub fn crop(&self, id: &str) -> Option<&Crop> {
        self.crops.crops.iter().find(|c| c.id == id)
    }

    pub fn machine(&self, id: &str) -> Option<&Machine> {
        self.machines.machines.iter().find(|m| m.id == id)
    }

    pub fn product(&self, id: &str) -> Option<&Product> {
        self.products.products.iter().find(|p| p.id == id)
    }

    pub fn puzzle_coins(&self, level: u32, stars: u8) -> Option<i64> {
        let formula = &self.puzzles.reward_formula;
        let mult = formula.star_multipliers.get(&stars.to_string())?;
        Some(((formula.base_coins + formula.coins_per_level * level as u64) as f64 * mult).floor()
            as i64)
    }

    pub fn puzzle_stars(&self, moves_left: u32) -> u8 {
        let s = &self.puzzles.star_moves_left;
        if moves_left >= s.three {
            3
        } else if moves_left >= s.two {
            2
        } else {
            1
        }
    }

    pub fn drop_table_for(&self, level: u32) -> Option<&DropTable> {
        self.puzzles
            .drop_tables
            .iter()
            .find(|t| t.level_range.0 <= level && level <= t.level_range.1)
    }

    /// Період ярмарку детермінований від календарного часу, як і тренди.
    pub fn fair_period(
        &self,
        now: chrono::DateTime<chrono::Utc>,
    ) -> (i64, chrono::DateTime<chrono::Utc>, chrono::DateTime<chrono::Utc>) {
        let cycle_sec = self.fairs.cycle_days as i64 * 86400;
        let period = now.timestamp().div_euclid(cycle_sec);
        let start = chrono::DateTime::from_timestamp(period * cycle_sec, 0)
            .expect("валідний timestamp");
        let end = chrono::DateTime::from_timestamp((period + 1) * cycle_sec, 0)
            .expect("валідний timestamp");
        (period, start, end)
    }

    pub fn fair_tier_for(&self, points: u64) -> Option<&RewardTier> {
        self.fairs.reward_tiers.iter().filter(|t| t.min_points <= points).last()
    }

    pub fn field(&self, id: &str) -> Option<&Field> {
        self.fields.fields.iter().find(|f| f.id == id)
    }

    pub fn region(&self, id: &str) -> Option<&Region> {
        self.regions.regions.iter().find(|r| r.id == id)
    }

    pub fn region_of_crop(&self, crop_id: &str) -> Option<&Region> {
        self.regions.regions.iter().find(|r| r.crops.iter().any(|c| c == crop_id))
    }

    /// Активний тренд детермінований від календарного часу: усі сервери
    /// та клієнти бачать той самий тренд без жодного стану в БД.
    pub fn active_trend(
        &self,
        now: chrono::DateTime<chrono::Utc>,
    ) -> (&Trend, chrono::DateTime<chrono::Utc>, chrono::DateTime<chrono::Utc>) {
        let rotation_sec = self.trends.rotation_days as i64 * 86400;
        let period = now.timestamp().div_euclid(rotation_sec);
        let idx = period.rem_euclid(self.trends.trends.len() as i64) as usize;
        let start = chrono::DateTime::from_timestamp(period * rotation_sec, 0)
            .expect("валідний timestamp");
        let end = chrono::DateTime::from_timestamp((period + 1) * rotation_sec, 0)
            .expect("валідний timestamp");
        (&self.trends.trends[idx], start, end)
    }

    pub fn company_level_for(&self, lifetime_leaves: u64) -> u32 {
        self.progression
            .company_levels
            .iter()
            .filter(|l| l.lifetime_leaves_required <= lifetime_leaves)
            .map(|l| l.level)
            .max()
            .unwrap_or(1)
    }

    pub fn plot_cost(&self, index: u32) -> Option<u64> {
        self.progression.plots.iter().find(|p| p.index == index).map(|p| p.cost_coins)
    }

    pub fn load(dir: impl AsRef<Path>) -> Result<Self> {
        let dir = dir.as_ref();
        let config = Self {
            crops: load_file(dir, "crops.json")?,
            products: load_file(dir, "products.json")?,
            machines: load_file(dir, "machines.json")?,
            progression: load_file(dir, "progression.json")?,
            fields: load_file(dir, "fields.json")?,
            puzzles: load_file(dir, "puzzles.json")?,
            fruit_ninja: load_file(dir, "fruit_ninja.json")?,
            recipe: load_file(dir, "recipe.json")?,
            trends: load_file(dir, "trends.json")?,
            regions: load_file(dir, "regions.json")?,
            fairs: load_file(dir, "fairs.json")?,
            brand: load_file(dir, "brand.json")?,
        };
        config.validate()?;
        Ok(config)
    }

    fn validate(&self) -> Result<()> {
        let crop_ids: Vec<&str> = self.crops.crops.iter().map(|c| c.id.as_str()).collect();
        let machine_ids: Vec<&str> = self.machines.machines.iter().map(|m| m.id.as_str()).collect();

        for product in &self.products.products {
            if !machine_ids.contains(&product.machine_id.as_str()) {
                bail!("продукт '{}' посилається на неіснуючу машину '{}'", product.id, product.machine_id);
            }
            if product.inputs.is_empty() {
                bail!("продукт '{}' не має інгредієнтів", product.id);
            }
            for input_id in product.inputs.keys() {
                if !crop_ids.contains(&input_id.as_str()) {
                    bail!("продукт '{}' посилається на неіснуючу культуру '{}'", product.id, input_id);
                }
            }
        }

        for machine in &self.machines.machines {
            if machine.levels.is_empty() {
                bail!("машина '{}' не має рівнів", machine.id);
            }
            for (i, level) in machine.levels.iter().enumerate() {
                if level.level != (i + 1) as u32 {
                    bail!("машина '{}': рівні мають іти підряд з 1, знайдено {}", machine.id, level.level);
                }
                if !(0.0..=1.0).contains(&level.premium_chance) {
                    bail!("машина '{}' рівень {}: premium_chance поза [0,1]", machine.id, level.level);
                }
                if level.craft_time_multiplier <= 0.0 || level.craft_time_multiplier > 1.0 {
                    bail!("машина '{}' рівень {}: craft_time_multiplier поза (0,1]", machine.id, level.level);
                }
            }
        }

        let mut prev_leaves = None;
        for cl in &self.progression.company_levels {
            if let Some(prev) = prev_leaves {
                if cl.lifetime_leaves_required <= prev {
                    bail!("рівень компанії {}: поріг листя має зростати", cl.level);
                }
            }
            prev_leaves = Some(cl.lifetime_leaves_required);
        }

        let board = &self.puzzles.board;
        if board.fruit_count < 3 {
            bail!("board.fruit_count має бути >= 3");
        }
        if board.cols < 3 || board.rows < 3 {
            bail!("board.cols та board.rows мають бути >= 3");
        }
        let design = &self.puzzles.level_design;
        if design.goal_count == 0 || design.goal_count > board.fruit_count {
            bail!("level_design.goal_count має бути в межах [1, fruit_count]");
        }
        if design.level_amount_mod == 0 || design.moves_level_mod == 0 {
            bail!("level_amount_mod та moves_level_mod мають бути >= 1 (модуль)");
        }
        if self.puzzles.star_moves_left.three <= self.puzzles.star_moves_left.two {
            bail!("star_moves_left.three має бути більшим за two");
        }
        if self.puzzles.session_ttl_secs <= 0 {
            bail!("session_ttl_secs має бути > 0");
        }

        for table in &self.puzzles.drop_tables {
            if table.level_range.0 > table.level_range.1 {
                bail!("таблиця дропу: некоректний діапазон рівнів {:?}", table.level_range);
            }
            for drop in &table.drops {
                if !(0.0..=1.0).contains(&drop.chance) {
                    bail!("дроп '{}': шанс поза [0,1]", drop.item);
                }
                if let Some(crop_id) = drop.item.strip_prefix("seed_") {
                    if !crop_ids.contains(&crop_id) {
                        bail!("дроп '{}' посилається на неіснуючу культуру '{}'", drop.item, crop_id);
                    }
                } else if drop.item != "parts" {
                    bail!("невідомий тип дропу '{}'", drop.item);
                }
            }
        }

        let ninja = &self.fruit_ninja;
        if ninja.fruit_count < 1 {
            bail!("fruit_ninja.fruit_count має бути >= 1");
        }
        if ninja.bomb_per_mille > 1000 {
            bail!("fruit_ninja.bomb_per_mille має бути в межах [0, 1000]");
        }
        if ninja.spawn_count <= ninja.win_score {
            bail!("fruit_ninja.spawn_count має бути більшим за win_score");
        }
        if ninja.reward_coins < 0 {
            bail!("fruit_ninja.reward_coins не може бути від'ємним");
        }
        if ninja.session_ttl_secs <= 0 {
            bail!("fruit_ninja.session_ttl_secs має бути > 0");
        }

        let recipe = &self.recipe;
        if recipe.fruit_count < 1 {
            bail!("recipe.fruit_count має бути >= 1");
        }
        if recipe.goal_count == 0 || recipe.goal_count > recipe.fruit_count {
            bail!("recipe.goal_count має бути в межах [1, fruit_count]");
        }
        if recipe.min_amount == 0 || recipe.max_amount < recipe.min_amount {
            bail!("recipe: потрібно 1 <= min_amount <= max_amount");
        }
        if recipe.reward_coins < 0 {
            bail!("recipe.reward_coins не може бути від'ємним");
        }
        if recipe.session_ttl_secs <= 0 {
            bail!("recipe.session_ttl_secs має бути > 0");
        }

        if self.products.premium_price_multiplier <= 1.0 {
            bail!("premium_price_multiplier має бути > 1.0");
        }

        if self.brand.rename_cooldown_days == 0 {
            bail!("brand.rename_cooldown_days має бути >= 1");
        }

        if self.fairs.cycle_days == 0 {
            bail!("fairs.cycle_days має бути >= 1");
        }
        if self.fairs.reward_tiers.is_empty() {
            bail!("потрібен хоча б один tier нагород ярмарку");
        }
        let mut prev_points = None;
        for tier in &self.fairs.reward_tiers {
            if let Some(prev) = prev_points {
                if tier.min_points <= prev {
                    bail!("min_points у tier-ах ярмарку мають зростати");
                }
            }
            prev_points = Some(tier.min_points);
        }

        if !self.fields.fields.iter().any(|f| f.unlock_cost_coins == 0) {
            bail!("потрібне хоча б одне стартове поле з unlock_cost_coins = 0");
        }
        for field in &self.fields.fields {
            if self.crop(&field.crop_id).is_none() {
                bail!("поле '{}' посилається на неіснуючу культуру '{}'", field.id, field.crop_id);
            }
            if field.beds == 0 {
                bail!("поле '{}' має мати хоча б одну грядку (beds >= 1)", field.id);
            }
        }

        if !self.regions.regions.iter().any(|r| r.unlock_cost_leaves == 0) {
            bail!("потрібен хоча б один стартовий регіон з unlock_cost_leaves = 0");
        }
        for crop in &self.crops.crops {
            let owners: Vec<&str> = self
                .regions
                .regions
                .iter()
                .filter(|r| r.crops.contains(&crop.id))
                .map(|r| r.id.as_str())
                .collect();
            if owners.len() != 1 {
                bail!(
                    "культура '{}' має належати рівно одному регіону, знайдено: {:?}",
                    crop.id,
                    owners
                );
            }
        }
        for region in &self.regions.regions {
            for crop_id in &region.crops {
                if self.crop(crop_id).is_none() {
                    bail!("регіон '{}' посилається на неіснуючу культуру '{}'", region.id, crop_id);
                }
            }
        }

        if self.trends.rotation_days == 0 {
            bail!("rotation_days має бути >= 1");
        }
        if self.trends.multiplier <= 1.0 {
            bail!("множник тренду має бути > 1.0");
        }
        if self.trends.trends.is_empty() {
            bail!("список трендів порожній");
        }
        for trend in &self.trends.trends {
            if self.product(&trend.product_id).is_none() {
                bail!("тренд '{}' посилається на неіснуючий продукт '{}'", trend.id, trend.product_id);
            }
        }

        let leaves_reachable_at_level_1 = self.products.products.iter().any(|p| {
            p.unlock_company_level <= 1
                && self
                    .machines
                    .machines
                    .iter()
                    .any(|m| m.id == p.machine_id && m.unlock_company_level <= 1)
        });
        if !leaves_reachable_at_level_1 {
            bail!(
                "замкнене коло прогресії: жоден продукт не доступний на 1 рівні компанії — \
                 гравець не зможе заробити перше листя"
            );
        }

        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn real_config_loads_and_validates() {
        let dir = Path::new(env!("CARGO_MANIFEST_DIR")).join("../shared/config");
        let config = GameConfig::load(dir).expect("конфіг має завантажуватись без помилок");
        assert!(!config.crops.crops.is_empty());
        assert!(!config.products.products.is_empty());
    }
}
