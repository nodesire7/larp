// Native garage operations: worldsmith by worldsmithh and the worldsmith contributors (GPL-3.0-or-later).
use crate::gbt_roster::{Key, Roster};
use crate::{game, gamethread, garage, lang, locate, scriptthread, spawn};
use menyoo_plugin_sdk::{MenuHandle, PluginContext, define_menyoo_plugin};
use std::collections::{HashMap, HashSet};
use std::sync::{Mutex, mpsc};
use std::thread::{self, JoinHandle};
use std::time::{Duration, Instant};

#[derive(Clone, Copy, Debug, Eq, Hash, PartialEq)]
enum Entry {
    Garage(Key, u32),
    Car(Key, u32),
}
#[derive(Clone, Copy)]
enum Action {
    Park(u64, Key, u32),
    Claim(u64),
    Refresh,
    Background,
    Call(Key, u32),
}
struct Worker {
    tx: mpsc::SyncSender<(u64, Action)>,
    result: mpsc::Receiver<String>,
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

// SDK v5 registers native rows for the lifetime of the plugin. Bind each action to a
// persistent inventory key and check it again in the live roster when it is invoked.
#[derive(Default)]
struct NativeRows {
    registered: HashSet<Entry>,
    names: HashMap<(bool, String), usize>,
}
impl NativeRows {
    fn sync(&mut self, roster: &Roster, mut add: impl FnMut(Entry, &str) -> bool) {
        let garages = roster
            .garages
            .iter()
            .map(|d| (Entry::Garage(d.key, d.place.property), &d.label));
        let cars = roster
            .cars
            .iter()
            .map(|c| (Entry::Car(c.item.key, c.item.hash), &c.name));
        for (entry, name) in garages.chain(cars) {
            if self.registered.contains(&entry) {
                continue;
            }
            let count = self
                .names
                .entry((matches!(entry, Entry::Garage(..)), name.clone()))
                .or_default();
            let label = if *count == 0 {
                name.clone()
            } else {
                format!("{name} ({})", *count + 1)
            };
            if add(entry, &label) {
                *count += 1;
                self.registered.insert(entry);
            }
        }
    }
}
struct GarageMenu {
    rows: NativeRows,
    vehicles: MenuHandle,
    destinations: MenuHandle,
    ctx: PluginContext,
}
impl GarageMenu {
    fn sync(&mut self, roster: &Roster) {
        let ctx = self.ctx;
        self.rows.sync(roster, |entry, name| match entry {
            Entry::Garage(key, property) => {
                self.destinations.on_action(
                    name,
                    "将当前乘坐的车辆存入此车库的空位。",
                    move || {
                        dispatch(
                            ctx,
                            Action::Park(ctx.current_vehicle().unwrap_or(0), key, property),
                        )
                    },
                ) != 0
            }
            Entry::Car(key, model) => {
                self.vehicles.on_action(
                    name,
                    "选择车名即可召唤。活动个人载具可用游戏手机叫车。",
                    move || dispatch(ctx, Action::Call(key, model)),
                ) != 0
            }
        });
    }
    fn run(&mut self, g: &locate::Game, action: Action) -> Result<String, String> {
        let ped = game::player_ped(g).map_err(|_| "请先进入单人存档")?;
        let all = garage::items(g, ped);
        if all.is_empty() {
            return Err("尚未读到角色物品栏，请等存档载入后刷新".into());
        }
        let roster = Roster::read(&all);
        self.sync(&roster);
        match action {
            Action::Refresh | Action::Background => Ok(format!(
                "{} 辆车，{} 个车库",
                roster.cars.len(),
                roster.garages.len()
            )),
            Action::Call(key, model) => {
                let car = roster.car(key, model).ok_or("这辆车已不在当前存档")?;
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
            Action::Park(v, ..) | Action::Claim(v) => {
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
                let message = if let Action::Park(_, key, property) = action {
                    let dest = roster.garage(key, property).ok_or("当前存档没有这座车库")?;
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
                    after
                        .iter()
                        .find(|i| {
                            i.ptr == ptr
                                && i.parent == dest.place.item
                                && i.slot == garage::joaat(&format!("slotid_vehicle_{spot}"))
                        })
                        .ok_or("未确认车辆已入库，请刷新查看")?;
                    format!(
                        "已存入 {}（车位 {}）。请在游戏里保存进度。",
                        dest.label, spot
                    )
                } else {
                    match existing {
                        Some(c) if c.active => {}
                        Some(c) => {
                            garage::make_item_active(g, ped, c.item.ptr, v)?;
                        }
                        None => {
                            garage::make_active(g, ped, v)?;
                        }
                    }
                    let after = Roster::read(&garage::items(g, ped));
                    let live_key = garage::linked_item(g, v);
                    after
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
                    "已确认为当前角色的个人载具，可用游戏手机叫车。".into()
                };
                self.reload(g, ped);
                Ok(message)
            }
        }
    }
    fn reload(&mut self, g: &locate::Game, ped: u64) {
        let all = garage::items(g, ped);
        self.sync(&Roster::read(&all));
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
    let destinations = menu
        .register_child_submenu("保存到车库", "选择车库名，将当前车辆存入该车库。")
        .ok_or("无法注册车库选择菜单")?;
    menu.on_action(
        "设为自己的车",
        "将当前乘坐的车登记为手机个人载具。",
        move || dispatch(ctx, Action::Claim(ctx.current_vehicle().unwrap_or(0))),
    );
    menu.on_action(
        "刷新车辆",
        "从当前存档重新读取车辆和车库。",
        move || dispatch(ctx, Action::Refresh),
    );
    let (tx, rx) = mpsc::sync_channel(1);
    let (notify, result) = mpsc::channel();
    let worker = thread::spawn(move || {
        let mut attached = None;
        let mut state = GarageMenu {
            ctx,
            vehicles: menu,
            destinations,
            rows: NativeRows::default(),
        };
        lang::set_code("zh-CN");
        for (base, action) in rx {
            let quiet = matches!(action, Action::Background);
            let error = |msg: &str| {
                if !quiet {
                    let _ = notify.send(msg.to_owned());
                }
            };
            if base == 0 {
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
                if let Action::Park(v, ..) | Action::Claim(v) = action {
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
                if !quiet {
                    let _ = notify.send(message);
                }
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
        next_refresh: Instant::now(),
        thread: worker,
    });
    Ok(())
}
fn tick(ctx: PluginContext) {
    let mut guard = WORKER.lock().unwrap();
    let Some(w) = guard.as_mut() else { return };
    for message in w.result.try_iter() {
        ctx.log_info(&message);
        ctx.notify("我的车库", "", &message);
    }
    if Instant::now() >= w.next_refresh {
        w.next_refresh = Instant::now() + Duration::from_secs(8);
        if ctx.local_ped().is_some() {
            let _ = w.tx.try_send((ctx.game_base(), Action::Background));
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
    name:"我的车库", version:"1.2.0", author:"A-FEI- · worldsmith by worldsmithh",
    description:"原生车库与游戏手机叫车 · worldsmith by worldsmithh",
    init:init, tick:Some(tick), shutdown:Some(shutdown),
}

#[cfg(test)]
mod native_menu_tests {
    use super::*;
    use crate::garage::{Garage, Item};
    use crate::gbt_roster::{Car, Destination};
    fn car(id: u8) -> Car {
        Car {
            item: Item {
                ptr: id.into(),
                key: [id; 16],
                parent: 1,
                slot: 1,
                hash: 50,
            },
            name: "Test Car".into(),
            active: false,
            parked: true,
        }
    }
    #[test]
    fn direct_rows_keep_the_clicked_record_across_refreshes() {
        let mut rows = NativeRows::default();
        let mut roster = Roster {
            cars: vec![car(1), car(2)],
            garages: vec![Destination {
                key: [8; 16],
                place: Garage {
                    item: 7,
                    spots: 3,
                    property: 9,
                },
                label: "Harbour".into(),
                free: Some(2),
            }],
        };
        let mut displayed = Vec::new();
        rows.sync(&roster, |entry, name| {
            displayed.push((entry, name.to_owned()));
            true
        });
        assert_eq!(
            displayed,
            vec![
                (Entry::Garage([8; 16], 9), "Harbour".into()),
                (Entry::Car([1; 16], 50), "Test Car".into()),
                (Entry::Car([2; 16], 50), "Test Car (2)".into())
            ]
        );
        roster.cars.reverse();
        rows.sync(&roster, |_, _| panic!("duplicate registration"));
        let Entry::Car(key, model) = displayed[1].0 else {
            panic!()
        };
        assert_eq!(roster.car(key, model).unwrap().item.ptr, 1);
        roster.cars.pop();
        assert!(roster.car(key, model).is_none());
        roster.cars.push(car(3));
        rows.sync(&roster, |_, _| false);
        let mut added = Vec::new();
        rows.sync(&roster, |e, n| {
            added.push((e, n.to_owned()));
            true
        });
        assert_eq!(
            added,
            vec![(Entry::Car([3; 16], 50), "Test Car (3)".into())]
        );
    }
}
