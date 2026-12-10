// Native garage operations: worldsmith by worldsmithh and the worldsmith contributors (GPL-3.0-or-later).
use crate::gbt_roster::{Key, Roster};
use crate::{game, gamethread, garage, lang, locate, scriptthread, spawn};
use menyoo_plugin_sdk::{PluginContext, define_menyoo_plugin};
use std::sync::{Mutex, mpsc};
use std::thread::{self, JoinHandle};
use std::time::{Duration, Instant};

enum Action {
    Park(u64),
    Claim(u64),
    Refresh,
    Background,
    Destination,
    Prev,
    Next,
    Call,
}
struct Worker {
    tx: mpsc::SyncSender<(u64, Action)>,
    result: mpsc::Receiver<(String, Vec<String>, bool)>,
    visible: bool,
    lines: Vec<String>,
    next_refresh: Instant,
    thread: JoinHandle<()>,
}
static WORKER: Mutex<Option<Worker>> = Mutex::new(None);

fn dispatch(ctx: PluginContext, action: Action) {
    if let Some(w) = WORKER.lock().unwrap().as_ref() {
        if w.tx.try_send((ctx.game_base(), action)).is_err() {
            ctx.notify("我的车库", "", "上一个车库操作正在进行");
        }
    }
}

struct GarageMenu {
    selected: Option<Key>,
    destination: Option<Key>,
    owner: u64,
    lines: Vec<String>,
}
impl GarageMenu {
    fn show(&mut self, roster: &Roster) {
        let ix = roster
            .cars
            .iter()
            .position(|c| Some(c.item.key) == self.selected)
            .unwrap_or(0);
        self.selected = roster.cars.get(ix).map(|c| c.item.key);
        let target = roster.target(self.destination);
        self.lines = vec![
            format!("我的车辆（{}）", roster.cars.len()),
            match target {
                Some(d) => format!(
                    "存入：{} · {}",
                    d.label,
                    if d.free.is_some() {
                        "有空位"
                    } else {
                        "已满"
                    }
                ),
                None if roster.garages.is_empty() => "当前存档没有可识别的原生车库".into(),
                None => "存入：请用「切换目标车库」选择".into(),
            },
        ];
        for (n, c) in roster.cars.iter().enumerate().skip(ix / 7 * 7).take(7) {
            self.lines.push(format!(
                "{} {}. {}",
                if n == ix { "▶" } else { " " },
                n + 1,
                c.label
            ));
        }
    }

    fn run(&mut self, g: &locate::Game, action: Action) -> Result<String, String> {
        self.lines.clear();
        let ped = game::player_ped(g).map_err(|_| "请先进入单人存档")?;
        let old = self.selected;
        let changed = self.owner != ped;
        if changed {
            self.selected = None;
            self.destination = None;
            self.owner = ped;
        }
        let all = garage::items(g, ped);
        if all.is_empty() {
            return Err("尚未读到角色物品栏，请等存档载入后刷新".into());
        }
        let roster = Roster::read(&all);
        self.show(&roster);
        match action {
            Action::Refresh | Action::Background => {
                return Ok(format!("已读取 {} 辆车", roster.cars.len()));
            }
            Action::Destination => {
                let count = roster.garages.len();
                if count == 0 {
                    return Err("当前角色没有可选车库".into());
                }
                let next = roster
                    .garages
                    .iter()
                    .position(|d| Some(d.key) == self.destination)
                    .map_or(0, |i| (i + 1) % count);
                self.destination = Some(roster.garages[next].key);
                self.show(&roster);
                return Ok(self.lines[1].clone());
            }
            Action::Prev | Action::Next => {
                let n = roster.cars.len();
                if n == 0 {
                    return Err("当前存档没有车辆记录".into());
                }
                let i = roster
                    .cars
                    .iter()
                    .position(|c| Some(c.item.key) == self.selected)
                    .unwrap_or(0);
                let i = (i + if matches!(action, Action::Next) {
                    1
                } else {
                    n - 1
                }) % n;
                self.selected = Some(roster.cars[i].item.key);
                self.show(&roster);
                return Ok(roster.cars[i].label.clone());
            }
            Action::Call => {
                let car = roster
                    .cars
                    .iter()
                    .find(|c| Some(c.item.key) == old && !changed)
                    .ok_or("请查看车辆列表后，再召唤选中的车辆")?;
                if car.active {
                    return Ok("该车已登记为活动个人载具，请使用对应角色的游戏手机叫车".into());
                }
                if !car.parked {
                    return Err("这条车辆记录没有可召回的车位".into());
                }
                let message = garage::call_car(g, ped, car.item.ptr)?;
                self.reload(g, ped);
                return Ok(message);
            }
            Action::Park(v) | Action::Claim(v) => {
                // Some Menyoo hosts do not report the occupied vehicle during a menu callback.
                let v = if v == 0 {
                    let (vehicle, seated) = crate::menu::carried(g, ped);
                    if !seated {
                        return Err("请先坐进目标车辆".into());
                    }
                    vehicle
                } else {
                    v
                };
                if !spawn::is_live_vehicle(g, v) {
                    return Err("请先坐进目标车辆".into());
                }
                let owner =
                    garage::character(g).ok_or("未能识别当前角色，请在单人自由行动时重试")?;
                let linked = garage::linked_item(g, v);
                let serial = garage::car_serial(g, v);
                let existing = roster
                    .cars
                    .iter()
                    .find(|c| {
                        linked.is_some() && crate::mem::read::<Key>(c.item.ptr + 0x20) == linked
                    })
                    .or_else(|| {
                        roster.cars.iter().find(|c| {
                            serial != 0
                                && crate::mem::read::<u32>(c.item.ptr + 0x5c) == Some(serial)
                        })
                    });
                if let Some(c) = existing {
                    if c.active && crate::mem::read::<u32>(c.item.ptr + 0x58) != Some(owner) {
                        return Err("这是另一位角色的活动个人载具".into());
                    }
                    if !c.parked && !c.active {
                        return Err("当前车辆的归属位置尚未识别".into());
                    }
                }
                let message = if matches!(action, Action::Park(_)) {
                    let dest = roster
                        .target(self.destination)
                        .ok_or("请先使用「切换目标车库」选择已拥有的车库")?;
                    if existing.is_some_and(|c| c.item.parent == dest.place.item) {
                        return Ok(format!("这辆车已经停在 {}", dest.label));
                    }
                    let spot = dest
                        .free
                        .ok_or_else(|| format!("{} 已满，请选择有空位的车库", dest.label))?;
                    let ptr = match existing {
                        Some(c) => garage::move_car(
                            g,
                            ped,
                            c.item.ptr,
                            dest.place.item,
                            spot,
                            dest.place.property,
                        )?,
                        None => {
                            garage::park_world_car(
                                g,
                                ped,
                                v,
                                dest.place.item,
                                dest.place.property,
                                garage::joaat(&format!("slotid_vehicle_{spot}")),
                                owner,
                            )?
                            .0
                        }
                    };
                    let after = garage::items(g, ped);
                    let written = after
                        .iter()
                        .find(|i| {
                            i.ptr == ptr
                                && i.parent == dest.place.item
                                && i.slot == garage::joaat(&format!("slotid_vehicle_{spot}"))
                        })
                        .ok_or("未确认车辆已入库，请刷新查看")?;
                    self.selected = Some(written.key);
                    format!(
                        "已存入 {}（车位 {}）。请在游戏里保存进度。",
                        dest.label, spot
                    )
                } else {
                    match existing {
                        Some(c) if c.active => {
                            self.selected = Some(c.item.key);
                        }
                        Some(c) => {
                            garage::make_item_active(g, ped, c.item.ptr, v)?;
                        }
                        None => {
                            garage::make_active(g, ped, v)?;
                        }
                    }
                    let after = Roster::read(&garage::items(g, ped));
                    let live_key = garage::linked_item(g, v);
                    let car = after
                        .cars
                        .iter()
                        .find(|c| {
                            c.active
                                && crate::mem::read::<u32>(c.item.ptr + 0x58) == Some(owner)
                                && ((live_key.is_some()
                                    && crate::mem::read::<Key>(c.item.ptr + 0x20) == live_key)
                                    || (serial != 0
                                        && crate::mem::read::<u32>(c.item.ptr + 0x5c)
                                            == Some(serial)))
                        })
                        .ok_or("未确认个人载具登记，请刷新列表后检查")?;
                    self.selected = Some(car.item.key);
                    "已确认为当前角色的个人载具，可用游戏手机叫车。".into()
                };
                self.reload(g, ped);
                Ok(message)
            }
        }
    }
    fn reload(&mut self, g: &locate::Game, ped: u64) {
        let all = garage::items(g, ped);
        if all.is_empty() {
            self.lines.clear();
        } else {
            self.show(&Roster::read(&all));
        }
    }
}

fn init(ctx: PluginContext) -> Result<(), String> {
    if !ctx.has_v5() {
        return Err("车库需要 Menyoo 插件接口 v5".into());
    }
    let caps = ctx.list_trainer_capabilities().replace(' ', "");
    if !(caps.contains("\"mode\":\"trainer\"") || caps.contains("\"mode\":\"both\"")) {
        return Err("车库需要单人修改器模式".into());
    }
    let menu = ctx
        .register_submenu("我的车库", "游戏原生车库 · worldsmith by worldsmithh")
        .ok_or("无法注册车库菜单")?;
    let (tx, rx) = mpsc::sync_channel(1);
    let (notify, result) = mpsc::channel();
    let worker = thread::spawn(move || {
        let mut attached = None;
        let mut state = GarageMenu {
            selected: None,
            destination: None,
            lines: vec![],
            owner: 0,
        };
        lang::set_code("zh-CN");
        for (base, action) in rx {
            let quiet = matches!(action, Action::Background);
            let error = |msg: &str| notify.send((msg.to_owned(), vec![msg.to_owned()], quiet));
            if base == 0 {
                state.selected = None;
                state.destination = None;
                state.owner = 0;
                let _ = error("请先载入单人游戏");
                continue;
            }
            if attached.is_none() {
                if unsafe {
                    !windows_sys::Win32::System::LibraryLoader::GetModuleHandleW(
                        "worldsmith.dll\0"
                            .encode_utf16()
                            .collect::<Vec<_>>()
                            .as_ptr(),
                    )
                    .is_null()
                } {
                    let _ = error("请先停用独立版 WorldSmith 并重启游戏");
                    continue;
                }
                let Some(g) = locate::verified_host(base) else {
                    let _ = error("未识别受支持的游戏版本或尚未进入游戏");
                    continue;
                };
                gamethread::install(&g);
                scriptthread::install(&g);
                attached = Some(g);
            }
            if let Some(g) = &attached {
                if g.base != base || ctx.game_base() != base {
                    let _ = error("游戏版本已切换，请重新载入插件");
                    continue;
                }
                if let Action::Park(v) | Action::Claim(v) = action {
                    if ctx.current_vehicle().unwrap_or(0) != v {
                        let _ = error("请坐进目标车辆后再操作");
                        continue;
                    }
                }
                let out =
                    std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| state.run(g, action)));
                let message = match out {
                    Ok(Ok(v)) | Ok(Err(v)) => v,
                    Err(_) => "操作中断，请重新进入存档后再试".into(),
                };
                let _ = notify.send((message, state.lines.clone(), quiet));
            }
        }
        if attached.is_some() {
            scriptthread::remove();
            gamethread::remove();
        }
    });
    *WORKER.lock().unwrap() = Some(Worker {
        tx,
        result,
        visible: false,
        lines: vec![],
        next_refresh: Instant::now(),
        thread: worker,
    });
    menu.on_action(
        "保存到目标车库",
        "坐进车内。有多个车库时先选择目标，已登记的车可移入空位。",
        move || dispatch(ctx, Action::Park(ctx.current_vehicle().unwrap_or(0))),
    );
    menu.on_action(
        "设为自己的车（手机叫车）",
        "认领当前车辆为活动私车，原活动车辆自动回库。",
        move || dispatch(ctx, Action::Claim(ctx.current_vehicle().unwrap_or(0))),
    );
    menu.on_action(
        "查看或刷新车辆列表",
        "列出原生车位与活动个人载具。上一辆、下一辆切换高亮。",
        move || {
            if let Some(w) = WORKER.lock().unwrap().as_mut() {
                w.visible = true;
                w.next_refresh = Instant::now() + Duration::from_secs(8);
            }
            dispatch(ctx, Action::Refresh);
        },
    );
    menu.on_action(
        "切换目标车库",
        "依次选择已拥有的车库。保存操作只使用所选车库的空位。",
        move || dispatch(ctx, Action::Destination),
    );
    menu.on_action("收起车辆列表", "关闭车辆清单。", || {
        if let Some(w) = WORKER.lock().unwrap().as_mut() {
            w.visible = false;
        }
    });
    menu.on_action("上一辆", "选中上一辆车。", move || {
        dispatch(ctx, Action::Prev)
    });
    menu.on_action("下一辆", "选中下一辆车。", move || {
        dispatch(ctx, Action::Next)
    });
    menu.on_action(
        "召唤选中的车辆",
        "按原生车辆记录叫到身边，原活动车辆回库。",
        move || dispatch(ctx, Action::Call),
    );
    Ok(())
}
fn tick(ctx: PluginContext) {
    let mut guard = WORKER.lock().unwrap();
    let Some(w) = guard.as_mut() else { return };
    for (message, lines, quiet) in w.result.try_iter() {
        w.lines = if lines.is_empty() {
            vec![message.clone()]
        } else {
            lines
        };
        if !quiet {
            ctx.log_info(&message);
            ctx.notify("我的车库", "", &message);
        }
    }
    if !w.visible {
        return;
    }
    if Instant::now() >= w.next_refresh {
        let _ = w.tx.try_send((ctx.game_base(), Action::Background));
        w.next_refresh = Instant::now() + Duration::from_secs(8);
    }
    if !w.lines.is_empty() {
        ctx.draw_overlay_rect(450, 32, 400, 18 + 25 * w.lines.len() as i32, 0x16191EEC);
        for (i, line) in w.lines.iter().enumerate() {
            let color = if line.starts_with('▶') {
                0x63DAFFFF
            } else {
                0xFFFFFFFF
            };
            ctx.draw_overlay_text(462, 40 + 25 * i as i32, line, color);
        }
    }
}
fn shutdown(_: PluginContext) {
    if let Some(w) = WORKER.lock().unwrap().take() {
        drop(w.tx);
        let _ = w.thread.join();
    }
}
define_menyoo_plugin! {
    name:"我的车库", version:"1.1.0", author:"A-FEI- · worldsmith by worldsmithh",
    description:"原生车库与游戏手机叫车 · worldsmith by worldsmithh",
    init:init, tick:Some(tick), shutdown:Some(shutdown),
}
