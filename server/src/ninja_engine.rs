use std::collections::HashSet;

use crate::config::GameConfig;
use crate::puzzle_engine::Rng;

pub struct SpawnItem {
    pub is_bomb: bool,
    pub fruit: u32,
}

pub fn generate_run(config: &GameConfig, seed: u64) -> Vec<SpawnItem> {
    let cfg = &config.fruit_ninja;
    let mut rng = Rng::new(seed);
    let mut items = Vec::with_capacity(cfg.spawn_count as usize);
    for _ in 0..cfg.spawn_count {
        let is_bomb = rng.below(1000) < cfg.bomb_per_mille;
        let fruit = rng.below(cfg.fruit_count);
        items.push(SpawnItem { is_bomb, fruit });
    }
    items
}

pub fn score_run(config: &GameConfig, seed: u64, sliced: &[u32]) -> Result<u32, &'static str> {
    let run = generate_run(config, seed);
    let mut seen = HashSet::new();
    let mut score = 0u32;
    for &index in sliced {
        let i = index as usize;
        if i >= run.len() {
            return Err("зріз поза межами послідовності");
        }
        if !seen.insert(index) {
            return Err("повторний зріз тієї самої цілі");
        }
        if run[i].is_bomb {
            return Err("не можна зарахувати зріз бомби");
        }
        score += 1;
    }
    Ok(score)
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::path::Path;

    fn test_config() -> GameConfig {
        let dir = Path::new(env!("CARGO_MANIFEST_DIR")).join("../shared/config");
        GameConfig::load(dir).expect("конфіг має завантажуватись")
    }

    #[test]
    fn same_seed_gives_same_run() {
        let config = test_config();
        let a = generate_run(&config, 777);
        let b = generate_run(&config, 777);
        let differ = generate_run(&config, 778);
        assert_eq!(a.len(), config.fruit_ninja.spawn_count as usize);
        assert!(a.iter().zip(&b).all(|(x, y)| x.is_bomb == y.is_bomb && x.fruit == y.fruit));
        assert!(a.iter().zip(&differ).any(|(x, y)| x.is_bomb != y.is_bomb || x.fruit != y.fruit));
    }

    #[test]
    fn fruit_indices_within_bounds() {
        let config = test_config();
        for item in generate_run(&config, 12345) {
            assert!(item.fruit < config.fruit_ninja.fruit_count);
        }
    }

    #[test]
    fn scoring_counts_distinct_fruit_slices() {
        let config = test_config();
        let run = generate_run(&config, 555);
        let fruit_indices: Vec<u32> =
            run.iter().enumerate().filter(|(_, it)| !it.is_bomb).map(|(i, _)| i as u32).take(5).collect();
        assert_eq!(score_run(&config, 555, &fruit_indices), Ok(fruit_indices.len() as u32));
    }

    #[test]
    fn slicing_a_bomb_is_rejected() {
        let config = test_config();
        let run = generate_run(&config, 555);
        let bomb_index = run.iter().position(|it| it.is_bomb).expect("має бути хоча б одна бомба") as u32;
        assert!(score_run(&config, 555, &[bomb_index]).is_err());
    }

    #[test]
    fn duplicate_and_out_of_range_rejected() {
        let config = test_config();
        assert!(score_run(&config, 1, &[0, 0]).is_err());
        assert!(score_run(&config, 1, &[config.fruit_ninja.spawn_count]).is_err());
    }
}
