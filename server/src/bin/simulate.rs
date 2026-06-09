//! Симуляція балансу: бот "грає" за казуального гравця кілька днів
//! за реальними конфігами і друкує криву прогресу.
//!
//! Запуск: cargo run --bin simulate

use std::collections::{HashMap, HashSet};

use farm_server::config::{Crop, GameConfig};
use rand::rngs::StdRng;
use rand::{Rng, SeedableRng};

const DAYS: i64 = 14;
const SESSION_STARTS: [i64; 3] = [8 * 3600, 13 * 3600, 20 * 3600];
const SESSION_LEN: i64 = 900;
const PUZZLE_TIME_SEC: i64 = 75;
const PUZZLES_PER_SESSION: u32 = 4;
const PUZZLE_STARS: u8 = 2;
const TICK_SEC: i64 = 15;
const INPUT_STOCK_CRAFTS: i64 = 2;
const PLOT_COIN_BUFFER: i64 = 100;

struct State {
    t: i64,
    coins: i64,
    leaves: i64,
    lifetime: i64,
    parts: i64,
    plots: u32,
    company_level: u32,
    puzzle_level: u32,
    inventory: HashMap<String, i64>,
    machines: HashMap<String, u32>,
    plantings: HashMap<u32, (String, i64)>,
    crafts: HashMap<String, (String, i64)>,
    regions: HashSet<String>,
    milestones: Vec<String>,
}

fn fmt_t(t: i64) -> String {
    format!("день {} {:02}:{:02}", t / 86400 + 1, (t % 86400) / 3600, (t % 3600) / 60)
}

impl State {
    fn new(cfg: &GameConfig) -> Self {
        let s = &cfg.progression.starting_state;
        Self {
            t: 0,
            coins: s.coins as i64,
            leaves: s.leaves as i64,
            lifetime: 0,
            parts: s.parts as i64,
            plots: s.plots_owned,
            company_level: 1,
            puzzle_level: 0,
            inventory: HashMap::new(),
            machines: HashMap::new(),
            plantings: HashMap::new(),
            crafts: HashMap::new(),
            regions: HashSet::new(),
            milestones: Vec::new(),
        }
    }

    fn inv(&self, id: &str) -> i64 {
        *self.inventory.get(id).unwrap_or(&0)
    }

    fn inv_add(&mut self, id: &str, n: i64) {
        *self.inventory.entry(id.to_string()).or_insert(0) += n;
    }

    fn add_leaves(&mut self, cfg: &GameConfig, n: i64) {
        self.leaves += n;
        self.lifetime += n;
        let new_level = cfg.company_level_for(self.lifetime as u64);
        if new_level > self.company_level {
            self.milestones
                .push(format!("{}: рівень компанії {} → {}", fmt_t(self.t), self.company_level, new_level));
            self.company_level = new_level;
        }
    }
}

fn crop_unlocked(cfg: &GameConfig, st: &State, crop: &Crop) -> bool {
    if crop.unlock_company_level > st.company_level {
        return false;
    }
    cfg.region_of_crop(&crop.id)
        .is_none_or(|r| r.unlock_cost_leaves == 0 || st.regions.contains(&r.id))
}

fn can_afford_seed(st: &State, crop: &Crop) -> bool {
    st.inv(&format!("seed_{}", crop.id)) > 0 || st.coins >= crop.seed_cost_coins as i64
}

/// Найкращий продукт (за ціною) серед відкритих рецептів цієї машини.
fn best_product<'a>(
    cfg: &'a GameConfig,
    st: &State,
    machine_id: &str,
) -> Option<&'a farm_server::config::Product> {
    cfg.products
        .products
        .iter()
        .filter(|p| p.machine_id == machine_id && p.unlock_company_level <= st.company_level)
        .max_by_key(|p| p.sell_price_coins)
}

/// Скільки якої сировини бот хоче тримати на складі під крафти.
fn input_targets(cfg: &GameConfig, st: &State) -> HashMap<String, i64> {
    let mut targets: HashMap<String, i64> = HashMap::new();
    for machine_id in st.machines.keys() {
        if let Some(product) = best_product(cfg, st, machine_id) {
            for (crop_id, qty) in &product.inputs {
                *targets.entry(crop_id.clone()).or_insert(0) += *qty as i64 * INPUT_STOCK_CRAFTS;
            }
        }
    }
    targets
}

fn harvest_ready(cfg: &GameConfig, st: &mut State) {
    let ready: Vec<u32> = st
        .plantings
        .iter()
        .filter(|(_, (_, ready_at))| *ready_at <= st.t)
        .map(|(plot, _)| *plot)
        .collect();
    for plot in ready {
        let (crop_id, _) = st.plantings.remove(&plot).unwrap();
        if let Some(crop) = cfg.crop(&crop_id) {
            st.inv_add(&crop_id, crop.yield_amount as i64);
        }
    }
}

fn collect_crafts(cfg: &GameConfig, st: &mut State, rng: &mut StdRng) {
    let ready: Vec<String> = st
        .crafts
        .iter()
        .filter(|(_, (_, ready_at))| *ready_at <= st.t)
        .map(|(m, _)| m.clone())
        .collect();
    for machine_id in ready {
        let (product_id, _) = st.crafts.remove(&machine_id).unwrap();
        let level = st.machines[&machine_id];
        let chance = cfg
            .machine(&machine_id)
            .and_then(|m| m.levels.iter().find(|l| l.level == level))
            .map_or(0.0, |l| l.premium_chance);
        let premium = rng.random::<f64>() < chance;
        let key = if premium { format!("premium:{product_id}") } else { product_id };
        st.inv_add(&key, 1);
    }
}

fn start_crafts(cfg: &GameConfig, st: &mut State) {
    let idle: Vec<String> =
        st.machines.keys().filter(|m| !st.crafts.contains_key(*m)).cloned().collect();
    for machine_id in idle {
        let Some(product) = best_product(cfg, st, &machine_id) else { continue };
        let has_inputs =
            product.inputs.iter().all(|(crop_id, qty)| st.inv(crop_id) >= *qty as i64);
        if !has_inputs {
            continue;
        }
        let level = st.machines[&machine_id];
        let mult = cfg
            .machine(&machine_id)
            .and_then(|m| m.levels.iter().find(|l| l.level == level))
            .map_or(1.0, |l| l.craft_time_multiplier);
        let craft_sec = (product.craft_time_sec as f64 * mult).round() as i64;
        let product_id = product.id.clone();
        let inputs: Vec<(String, i64)> =
            product.inputs.iter().map(|(c, q)| (c.clone(), *q as i64)).collect();
        for (crop_id, qty) in inputs {
            st.inv_add(&crop_id, -qty);
        }
        st.crafts.insert(machine_id, (product_id, st.t + craft_sec));
    }
}

fn sell(cfg: &GameConfig, st: &mut State) {
    // Продукти продаємо всі одразу.
    let product_items: Vec<(String, i64)> = st
        .inventory
        .iter()
        .filter(|(id, amount)| {
            **amount > 0 && cfg.product(id.strip_prefix("premium:").unwrap_or(id)).is_some()
        })
        .map(|(id, amount)| (id.clone(), *amount))
        .collect();
    for (item_id, amount) in product_items {
        let (product_id, premium) = match item_id.strip_prefix("premium:") {
            Some(p) => (p, true),
            None => (item_id.as_str(), false),
        };
        let product = cfg.product(product_id).unwrap();
        let unit = if premium {
            (product.sell_price_coins as f64 * cfg.products.premium_price_multiplier).floor() as i64
        } else {
            product.sell_price_coins as i64
        };
        st.coins += unit * amount;
        st.inventory.insert(item_id, 0);
        st.add_leaves(cfg, product.reputation_leaves as i64 * amount);
    }

    // Сировину — лише надлишок понад запас для крафтів.
    let targets = input_targets(cfg, st);
    let raw_items: Vec<(String, i64)> = st
        .inventory
        .iter()
        .filter(|(id, amount)| **amount > 0 && cfg.crop(id).is_some())
        .map(|(id, amount)| (id.clone(), *amount))
        .collect();
    for (crop_id, amount) in raw_items {
        let keep = *targets.get(&crop_id).unwrap_or(&0);
        let excess = amount - keep;
        if excess > 0 {
            let crop = cfg.crop(&crop_id).unwrap();
            st.coins += crop.raw_sell_price_coins as i64 * excess;
            st.inventory.insert(crop_id, keep);
        }
    }
}

fn shop(cfg: &GameConfig, st: &mut State) {
    // 1. Машини — головний пріоритет.
    for machine in &cfg.machines.machines {
        if st.machines.contains_key(&machine.id)
            || machine.unlock_company_level > st.company_level
            || st.coins < machine.build_cost_coins as i64
            || st.parts < machine.build_cost_parts as i64
        {
            continue;
        }
        st.coins -= machine.build_cost_coins as i64;
        st.parts -= machine.build_cost_parts as i64;
        st.machines.insert(machine.id.clone(), 1);
        st.milestones.push(format!("{}: збудовано '{}'", fmt_t(st.t), machine.name_uk));
    }

    // 2. Регіони — пріоритетніші за апгрейди: відкривають нові культури.
    for region in &cfg.regions.regions {
        if region.unlock_cost_leaves == 0 || st.regions.contains(&region.id) {
            continue;
        }
        if st.leaves >= region.unlock_cost_leaves as i64 {
            st.leaves -= region.unlock_cost_leaves as i64;
            st.regions.insert(region.id.clone());
            st.milestones.push(format!(
                "{}: відкрито регіон '{}' (-{} листя)",
                fmt_t(st.t),
                region.name_uk,
                region.unlock_cost_leaves
            ));
        }
    }

    // 3. Якщо є актуальний закритий регіон (його культури скоро доступні) —
    //    відкладаємо листя на нього і не витрачаємось на апгрейди.
    let saving_for_region = cfg.regions.regions.iter().any(|r| {
        r.unlock_cost_leaves > 0
            && !st.regions.contains(&r.id)
            && r.crops.iter().any(|crop_id| {
                cfg.crop(crop_id)
                    .is_some_and(|c| c.unlock_company_level <= st.company_level + 1)
            })
    });
    // 4. Покращення — найдешевше доступне (якщо не збираємо на регіон).
    while !saving_for_region {
        let cheapest = st
            .machines
            .iter()
            .filter_map(|(id, level)| {
                cfg.machine(id)
                    .and_then(|m| m.levels.iter().find(|l| l.level == level + 1))
                    .map(|l| (id.clone(), l.level, l.upgrade_cost_leaves as i64))
            })
            .min_by_key(|(_, _, cost)| *cost);
        match cheapest {
            Some((id, next_level, cost)) if st.leaves >= cost => {
                st.leaves -= cost;
                st.machines.insert(id.clone(), next_level);
                st.milestones.push(format!(
                    "{}: '{}' покращено до рівня {} (-{} листя)",
                    fmt_t(st.t),
                    id,
                    next_level,
                    cost
                ));
            }
            _ => break,
        }
    }

    // 5. Нова ділянка, якщо лишається буфер на насіння.
    while let Some(cost) = cfg.plot_cost(st.plots + 1) {
        if st.coins >= cost as i64 + PLOT_COIN_BUFFER {
            st.coins -= cost as i64;
            st.plots += 1;
            st.milestones.push(format!("{}: куплено ділянку №{}", fmt_t(st.t), st.plots));
        } else {
            break;
        }
    }
}

fn plant_seed(st: &mut State, crop: &Crop) {
    let seed_key = format!("seed_{}", crop.id);
    if st.inv(&seed_key) > 0 {
        st.inv_add(&seed_key, -1);
    } else {
        st.coins -= crop.seed_cost_coins as i64;
    }
}

fn plant(cfg: &GameConfig, st: &mut State, max_grow_sec: Option<i64>) {
    let empty: Vec<u32> = (1..=st.plots).filter(|p| !st.plantings.contains_key(p)).collect();
    for plot in empty {
        let targets = input_targets(cfg, st);
        // Спочатку — сировина, якої бракує для крафтів.
        let deficit_crop = targets
            .iter()
            .filter(|(crop_id, target)| {
                let planted = st
                    .plantings
                    .values()
                    .filter(|(c, _)| c == *crop_id)
                    .map(|_| {
                        cfg.crop(crop_id).map_or(0, |c| c.yield_amount as i64)
                    })
                    .sum::<i64>();
                st.inv(crop_id) + planted < **target
            })
            .filter_map(|(crop_id, _)| cfg.crop(crop_id))
            .filter(|c| {
                crop_unlocked(cfg, st, c)
                    && can_afford_seed(st, c)
                    && max_grow_sec.is_none_or(|m| (c.grow_time_sec as i64) <= m)
            })
            .max_by_key(|c| c.grow_time_sec);

        let chosen = deficit_crop.or_else(|| {
            let candidates: Vec<&Crop> = cfg
                .crops
                .crops
                .iter()
                .filter(|c| {
                    crop_unlocked(cfg, st, c)
                        && can_afford_seed(st, c)
                        && max_grow_sec.is_none_or(|m| (c.grow_time_sec as i64) <= m)
                })
                .collect();
            match max_grow_sec {
                // Під час сесії — найкращий прибуток за хвилину.
                Some(_) => candidates.into_iter().max_by(|a, b| {
                    let ppm = |c: &Crop| {
                        (c.yield_amount as f64 * c.raw_sell_price_coins as f64
                            - c.seed_cost_coins as f64)
                            / (c.grow_time_sec as f64 / 60.0)
                    };
                    ppm(a).total_cmp(&ppm(b))
                }),
                // На ніч — максимальний абсолютний прибуток з ділянки.
                None => candidates.into_iter().max_by_key(|c| {
                    c.yield_amount as i64 * c.raw_sell_price_coins as i64
                        - c.seed_cost_coins as i64
                }),
            }
        });

        if let Some(crop) = chosen {
            plant_seed(st, crop);
            st.plantings.insert(plot, (crop.id.clone(), st.t + crop.grow_time_sec as i64));
        }
    }
}

fn play_puzzle(cfg: &GameConfig, st: &mut State, rng: &mut StdRng) {
    let level = st.puzzle_level + 1;
    if let Some(coins) = cfg.puzzle_coins(level, PUZZLE_STARS) {
        st.coins += coins;
    }
    if let Some(table) = cfg.drop_table_for(level) {
        for drop in &table.drops {
            if rng.random::<f64>() < drop.chance {
                if drop.item == "parts" {
                    st.parts += drop.amount as i64;
                } else {
                    st.inv_add(&drop.item, drop.amount as i64);
                }
            }
        }
    }
    st.puzzle_level = level;
}

fn main() -> anyhow::Result<()> {
    let config_dir =
        std::env::var("CONFIG_DIR").unwrap_or_else(|_| "../shared/config".to_string());
    let cfg = GameConfig::load(&config_dir)?;
    let mut rng = StdRng::seed_from_u64(42);
    let mut st = State::new(&cfg);

    println!("Симуляція: {DAYS} днів, 3 сесії/день по {} хв, до {PUZZLES_PER_SESSION} головоломок/сесію\n", SESSION_LEN / 60);
    println!(
        "{:>5} | {:>8} | {:>6} | {:>8} | {:>6} | {:>6} | {:>7} | машини",
        "день", "монети", "листя", "lifetime", "рівень", "puzzle", "ділянки"
    );
    println!("{}", "-".repeat(85));

    for day in 0..DAYS {
        for start in SESSION_STARTS {
            st.t = day * 86400 + start;
            let session_end = st.t + SESSION_LEN;
            let mut puzzles_done = 0u32;

            while st.t < session_end {
                harvest_ready(&cfg, &mut st);
                collect_crafts(&cfg, &mut st, &mut rng);
                start_crafts(&cfg, &mut st);
                sell(&cfg, &mut st);
                shop(&cfg, &mut st);
                let remaining = session_end - st.t;
                plant(&cfg, &mut st, Some(remaining));

                if puzzles_done < PUZZLES_PER_SESSION {
                    play_puzzle(&cfg, &mut st, &mut rng);
                    puzzles_done += 1;
                    st.t += PUZZLE_TIME_SEC;
                } else {
                    st.t += TICK_SEC;
                }
            }

            // Кінець сесії: зібрати готове і засадити все "на ніч".
            st.t = session_end;
            harvest_ready(&cfg, &mut st);
            collect_crafts(&cfg, &mut st, &mut rng);
            start_crafts(&cfg, &mut st);
            sell(&cfg, &mut st);
            shop(&cfg, &mut st);
            plant(&cfg, &mut st, None);
        }

        let machines_str = {
            let mut m: Vec<String> =
                st.machines.iter().map(|(id, lvl)| format!("{id}:{lvl}")).collect();
            m.sort();
            if m.is_empty() { "—".to_string() } else { m.join(", ") }
        };
        println!(
            "{:>5} | {:>8} | {:>6} | {:>8} | {:>6} | {:>6} | {:>7} | {}",
            day + 1,
            st.coins,
            st.leaves,
            st.lifetime,
            st.company_level,
            st.puzzle_level,
            st.plots,
            machines_str
        );
    }

    println!("\nВіхи:");
    for m in &st.milestones {
        println!("  {m}");
    }

    Ok(())
}
