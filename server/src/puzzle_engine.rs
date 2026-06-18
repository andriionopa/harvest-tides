use std::collections::HashSet;

use serde::{Deserialize, Serialize};

use crate::config::GameConfig;

const MULTIPLIER: u64 = 0x2545_F491_4F6C_DD1D;
const NONZERO_FALLBACK: u64 = 0x9E37_79B9_7F4A_7C15;
const GOAL_SEED_TWEAK: u64 = 0xD1B5_4A32_D192_ED03;

pub struct Rng(u64);

impl Rng {
    pub fn new(seed: u64) -> Self {
        Self(if seed == 0 { NONZERO_FALLBACK } else { seed })
    }

    pub fn next_u64(&mut self) -> u64 {
        let mut x = self.0;
        x ^= x >> 12;
        x ^= x << 25;
        x ^= x >> 27;
        self.0 = x;
        x.wrapping_mul(MULTIPLIER)
    }

    pub fn below(&mut self, bound: u32) -> u32 {
        (self.next_u64() % bound as u64) as u32
    }
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct Goal {
    pub fruit: u32,
    pub amount: u32,
}

pub struct LevelSpec {
    pub goals: Vec<Goal>,
    pub move_limit: u32,
}

#[derive(Debug, Clone, Copy)]
pub struct SwapMove {
    pub ax: u32,
    pub ay: u32,
    pub bx: u32,
    pub by: u32,
}

pub struct Outcome {
    pub won: bool,
    pub moves_used: u32,
    pub stars: u8,
}

pub fn generate_level(config: &GameConfig, level: u32, seed: u64) -> LevelSpec {
    let design = &config.puzzles.level_design;
    let fruit_count = config.puzzles.board.fruit_count;
    let mut rng = Rng::new(seed ^ GOAL_SEED_TWEAK);
    let mut pool: Vec<u32> = (0..fruit_count).collect();
    let mut goals = Vec::new();
    let mut used = HashSet::new();
    for i in 0..design.goal_count {
        if pool.is_empty() {
            break;
        }
        let pick = rng.below(pool.len() as u32) as usize;
        let fruit = pool.remove(pick);
        let mut amount =
            design.base_amount + i * design.amount_step + rng.below(4) * 2 + level % design.level_amount_mod;
        while used.contains(&amount) {
            amount += 1;
        }
        used.insert(amount);
        goals.push(Goal { fruit, amount });
    }
    let move_limit = design.moves_base + level % design.moves_level_mod;
    LevelSpec { goals, move_limit }
}

struct Board {
    cols: u32,
    rows: u32,
    fruit_count: u32,
    grid: Vec<i32>,
    rng: Rng,
}

impl Board {
    fn new(config: &GameConfig, seed: u64) -> Self {
        let b = &config.puzzles.board;
        let mut board = Board {
            cols: b.cols,
            rows: b.rows,
            fruit_count: b.fruit_count,
            grid: vec![-1; (b.cols * b.rows) as usize],
            rng: Rng::new(seed),
        };
        board.fill();
        board
    }

    fn idx(&self, c: u32, r: u32) -> usize {
        (r * self.cols + c) as usize
    }

    fn at(&self, c: u32, r: u32) -> i32 {
        self.grid[self.idx(c, r)]
    }

    fn set(&mut self, c: u32, r: u32, value: i32) {
        let i = self.idx(c, r);
        self.grid[i] = value;
    }

    fn in_bounds(&self, c: u32, r: u32) -> bool {
        c < self.cols && r < self.rows
    }

    fn fill(&mut self) {
        for r in 0..self.rows {
            for c in 0..self.cols {
                loop {
                    let f = self.rng.below(self.fruit_count) as i32;
                    let bad_h = c >= 2 && self.at(c - 1, r) == f && self.at(c - 2, r) == f;
                    let bad_v = r >= 2 && self.at(c, r - 1) == f && self.at(c, r - 2) == f;
                    if !bad_h && !bad_v {
                        self.set(c, r, f);
                        break;
                    }
                }
            }
        }
    }

    fn find_matches(&self) -> Vec<bool> {
        let mut matched = vec![false; self.grid.len()];
        for r in 0..self.rows {
            let mut c = 0;
            while c < self.cols {
                let t = self.at(c, r);
                if t < 0 {
                    c += 1;
                    continue;
                }
                let mut run = 1;
                while c + run < self.cols && self.at(c + run, r) == t {
                    run += 1;
                }
                if run >= 3 {
                    for k in 0..run {
                        matched[self.idx(c + k, r)] = true;
                    }
                }
                c += run;
            }
        }
        for c in 0..self.cols {
            let mut r = 0;
            while r < self.rows {
                let t = self.at(c, r);
                if t < 0 {
                    r += 1;
                    continue;
                }
                let mut run = 1;
                while r + run < self.rows && self.at(c, r + run) == t {
                    run += 1;
                }
                if run >= 3 {
                    for k in 0..run {
                        matched[self.idx(c, r + k)] = true;
                    }
                }
                r += run;
            }
        }
        matched
    }

    fn collapse(&mut self) {
        for c in 0..self.cols {
            let mut write = self.rows as i32 - 1;
            for r in (0..self.rows).rev() {
                let v = self.at(c, r);
                if v >= 0 {
                    self.set(c, write as u32, v);
                    write -= 1;
                }
            }
            while write >= 0 {
                let f = self.rng.below(self.fruit_count) as i32;
                self.set(c, write as u32, f);
                write -= 1;
            }
        }
    }

    fn swap(&mut self, mv: &SwapMove) {
        let a = self.idx(mv.ax, mv.ay);
        let b = self.idx(mv.bx, mv.by);
        self.grid.swap(a, b);
    }

    fn resolve(&mut self, cleared: &mut [u32]) {
        loop {
            let matched = self.find_matches();
            if !matched.iter().any(|&m| m) {
                return;
            }
            for r in 0..self.rows {
                for c in 0..self.cols {
                    if matched[self.idx(c, r)] {
                        let v = self.at(c, r);
                        if v >= 0 {
                            cleared[v as usize] += 1;
                            self.set(c, r, -1);
                        }
                    }
                }
            }
            self.collapse();
        }
    }
}

fn adjacent(mv: &SwapMove) -> bool {
    let dx = (mv.ax as i64 - mv.bx as i64).abs();
    let dy = (mv.ay as i64 - mv.by as i64).abs();
    dx + dy == 1
}

pub fn replay(
    config: &GameConfig,
    seed: u64,
    goals: &[Goal],
    move_limit: u32,
    moves: &[SwapMove],
) -> Result<Outcome, &'static str> {
    if moves.len() as u32 > move_limit {
        return Err("забагато ходів для цього рівня");
    }
    let mut board = Board::new(config, seed);
    let mut cleared = vec![0u32; board.fruit_count as usize];
    for mv in moves {
        if !board.in_bounds(mv.ax, mv.ay) || !board.in_bounds(mv.bx, mv.by) {
            return Err("хід поза межами поля");
        }
        if !adjacent(mv) {
            return Err("хід між несуміжними клітинками");
        }
        board.swap(mv);
        if !board.find_matches().iter().any(|&m| m) {
            return Err("хід не утворює матчу");
        }
        board.resolve(&mut cleared);
    }
    let won = goals.iter().all(|g| {
        (g.fruit as usize) < cleared.len() && cleared[g.fruit as usize] >= g.amount
    });
    let moves_used = moves.len() as u32;
    let stars = if won { config.puzzle_stars(move_limit - moves_used) } else { 0 };
    Ok(Outcome { won, moves_used, stars })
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
    fn fill_has_no_initial_matches() {
        let config = test_config();
        let board = Board::new(&config, 123456789);
        assert!(!board.find_matches().iter().any(|&m| m));
    }

    #[test]
    fn same_seed_gives_same_board() {
        let config = test_config();
        let a = Board::new(&config, 42);
        let b = Board::new(&config, 42);
        assert_eq!(a.grid, b.grid);
        let c = Board::new(&config, 43);
        assert_ne!(a.grid, c.grid);
    }

    #[test]
    fn empty_move_list_never_wins() {
        let config = test_config();
        let goals = vec![Goal { fruit: 0, amount: 5 }];
        let outcome = replay(&config, 99, &goals, 20, &[]).unwrap();
        assert!(!outcome.won);
        assert_eq!(outcome.stars, 0);
    }

    #[test]
    fn too_many_moves_rejected() {
        let config = test_config();
        let goals = vec![Goal { fruit: 0, amount: 1 }];
        let moves = vec![SwapMove { ax: 0, ay: 0, bx: 1, by: 0 }; 5];
        assert!(replay(&config, 1, &goals, 3, &moves).is_err());
    }

    #[test]
    fn crafted_swap_clears_line() {
        let config = test_config();
        let cols = config.puzzles.board.cols;
        let rows = config.puzzles.board.rows;
        let mut board = Board {
            cols,
            rows,
            fruit_count: config.puzzles.board.fruit_count,
            grid: Vec::new(),
            rng: Rng::new(1),
        };
        board.grid = (0..cols * rows).map(|i| ((i % 5) + 1) as i32).collect();
        board.set(0, 0, 0);
        board.set(2, 0, 0);
        board.set(1, 1, 0);
        let mv = SwapMove { ax: 1, ay: 1, bx: 1, by: 0 };
        board.swap(&mv);
        assert!(board.find_matches().iter().any(|&m| m));
        let mut cleared = vec![0u32; board.fruit_count as usize];
        board.resolve(&mut cleared);
        assert!(cleared[0] >= 3);
    }
}
