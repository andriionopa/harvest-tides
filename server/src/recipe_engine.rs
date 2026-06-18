use std::collections::HashSet;

use crate::config::GameConfig;
use crate::puzzle_engine::{Goal, Rng};

pub struct Recipe {
    pub goals: Vec<Goal>,
    pub bag: Vec<u32>,
}

pub fn generate(config: &GameConfig, seed: u64) -> Recipe {
    let cfg = &config.recipe;
    let mut rng = Rng::new(seed);

    let mut pool: Vec<u32> = (0..cfg.fruit_count).collect();
    let mut goals = Vec::new();
    for _ in 0..cfg.goal_count {
        if pool.is_empty() {
            break;
        }
        let pick = rng.below(pool.len() as u32) as usize;
        let fruit = pool.remove(pick);
        let amount = cfg.min_amount + rng.below(cfg.max_amount - cfg.min_amount + 1);
        goals.push(Goal { fruit, amount });
    }

    let mut bag = Vec::new();
    for g in &goals {
        for _ in 0..(g.amount + cfg.slack) {
            bag.push(g.fruit);
        }
    }
    for _ in 0..cfg.filler_count {
        bag.push(rng.below(cfg.fruit_count));
    }
    for i in (1..bag.len()).rev() {
        let j = rng.below((i + 1) as u32) as usize;
        bag.swap(i, j);
    }

    Recipe { goals, bag }
}

pub fn score(config: &GameConfig, seed: u64, collected: &[u32]) -> Result<bool, &'static str> {
    let recipe = generate(config, seed);
    let mut seen = HashSet::new();
    let mut counts = vec![0u32; config.recipe.fruit_count as usize];
    for &index in collected {
        let i = index as usize;
        if i >= recipe.bag.len() {
            return Err("вибір поза межами");
        }
        if !seen.insert(index) {
            return Err("повторний вибір тієї самої цілі");
        }
        counts[recipe.bag[i] as usize] += 1;
    }
    Ok(recipe.goals.iter().all(|g| counts[g.fruit as usize] >= g.amount))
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
    fn same_seed_gives_same_recipe() {
        let config = test_config();
        let a = generate(&config, 4242);
        let b = generate(&config, 4242);
        assert_eq!(a.bag, b.bag);
        assert_eq!(a.goals.len(), config.recipe.goal_count as usize);
    }

    #[test]
    fn bag_contains_enough_of_each_goal() {
        let config = test_config();
        let r = generate(&config, 909);
        for g in &r.goals {
            let have = r.bag.iter().filter(|&&f| f == g.fruit).count() as u32;
            assert!(have >= g.amount, "у мішку має вистачати фруктів для цілі");
        }
    }

    #[test]
    fn collecting_required_indices_wins() {
        let config = test_config();
        let r = generate(&config, 909);
        let mut collected = Vec::new();
        for g in &r.goals {
            let idxs: Vec<u32> = r
                .bag
                .iter()
                .enumerate()
                .filter(|&(_, &f)| f == g.fruit)
                .map(|(i, _)| i as u32)
                .take(g.amount as usize)
                .collect();
            collected.extend(idxs);
        }
        assert_eq!(score(&config, 909, &collected), Ok(true));
    }

    #[test]
    fn missing_one_fruit_loses() {
        let config = test_config();
        let r = generate(&config, 909);
        let g = &r.goals[0];
        let idxs: Vec<u32> = r
            .bag
            .iter()
            .enumerate()
            .filter(|&(_, &f)| f == g.fruit)
            .map(|(i, _)| i as u32)
            .take((g.amount - 1) as usize)
            .collect();
        assert_eq!(score(&config, 909, &idxs), Ok(false));
    }

    #[test]
    fn duplicate_and_out_of_range_rejected() {
        let config = test_config();
        assert!(score(&config, 1, &[0, 0]).is_err());
        let len = generate(&config, 1).bag.len() as u32;
        assert!(score(&config, 1, &[len]).is_err());
    }
}
