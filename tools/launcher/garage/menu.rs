// Native garage operations: worldsmith by worldsmithh and the worldsmith contributors (GPL-3.0-or-later).
use crate::{game, gamethread, garage, lang, locate, scriptthread, spawn};
use menyoo_plugin_sdk::{PluginContext, define_menyoo_plugin};
use std::sync::{Mutex, mpsc};
use std::thread::{self, JoinHandle};

enum Action {
    Park(u64),
    Claim(u64),
    Refresh,
    Prev,
    Next,
    Call,
}
struct Worker {
    tx: mpsc::SyncSender<(u64, Action)>,
    result: mpsc::Receiver<String>,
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
    cars: Vec<([u8; 16], String)>,
    index: usize,
    owner: u64,
}
impl GarageMenu {
    fn refresh(&mut self, g: &locate::Game, ped: u64) {
        let old = self.cars.get(self.index).map(|c| c.0);
        let all = garage::items(g, ped);
        let garages = garage::garages(&all);
        let names = include_str!("vehicle-names.txt");
        self.cars = garage::cars(&all)
            .into_iter()
            .filter_map(|car| {
                let place = garages.iter().find(|p| p.item == car.parent)?;
                let name = names.lines().map(str::trim).find(|n| {
                    garage::joaat(&format!("vehiclespec_{n}_base_spec_item")) == car.hash
                });
                let label = format!(
                    "{} · 车库 {:08X}",
                    name.map(str::to_owned)
                        .unwrap_or_else(|| format!("{:08X}", car.hash)),
                    place.property
                );
                Some((car.key, label))
            })
            .collect();
        self.cars.sort_by(|a, b| a.1.cmp(&b.1).then(a.0.cmp(&b.0)));
        self.index = self.cars.iter().position(|c| Some(c.0) == old).unwrap_or(0);
        self.owner = ped;
    }

    fn run(&mut self, g: &locate::Game, action: Action) -> Result<String, String> {
        let ped = game::player_ped(g).map_err(|_| "请先进入单人存档".to_string())?;
        if self.owner != ped {
            self.refresh(g, ped);
            if matches!(action, Action::Call) {
                return Err("当前角色已变化，请重新选择车辆".into());
            }
        }
        match action {
            Action::Park(v) | Action::Claim(v) => {
                if v == 0 || !spawn::is_live_vehicle(g, v) {
                    return Err("请先坐进要存入车库的车辆".into());
                }
                let serial = garage::car_serial(g, v);
                let all = garage::items(g, ped);
                let existing = garage::cars(&all)
                    .into_iter()
                    .find(|c| serial != 0 && crate::mem::read::<u32>(c.ptr + 0x5c) == Some(serial));
                let result = if matches!(action, Action::Park(_)) {
                    if existing.is_some() {
                        return Err("这辆车已经登记在个人车辆记录中".into());
                    }
                    garage::make_mine(g, ped, v)?;
                    "已将当前车辆存入游戏原生车库。".to_owned()
                } else if let Some(car) = existing {
                    if !garage::garages(&all).iter().any(|p| p.item == car.parent) {
                        return Err("这辆车已经登记为个人载具".into());
                    }
                    garage::make_item_active(g, ped, car.ptr, v)?;
                    "已将这辆车库车辆设为手机个人载具。".to_owned()
                } else {
                    garage::make_active(g, ped, v)?
                };
                self.refresh(g, ped);
                return Ok(result);
            }
            Action::Refresh => self.refresh(g, ped),
            Action::Prev | Action::Next => {
                if self.cars.is_empty() {
                    self.refresh(g, ped);
                }
                let n = self.cars.len();
                if n > 0 {
                    self.index = (self.index
                        + if matches!(action, Action::Next) {
                            1
                        } else {
                            n - 1
                        })
                        % n;
                }
            }
            Action::Call => {
                let key = self.cars.get(self.index).ok_or("请先刷新并选择一辆车")?.0;
                let all = garage::items(g, ped);
                let garages = garage::garages(&all);
                let car = garage::cars(&all)
                    .into_iter()
                    .find(|c| c.key == key && garages.iter().any(|p| p.item == c.parent))
                    .ok_or("车位已变化，请刷新列表")?;
                let result = garage::call_car(g, ped, car.ptr)?;
                self.refresh(g, ped);
                return Ok(result);
            }
        }
        Ok(self
            .cars
            .get(self.index)
            .map(|c| format!("{}/{}  {}", self.index + 1, self.cars.len(), c.1))
            .unwrap_or_else(|| "当前角色车库中没有已停放的车辆".into()))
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
            cars: vec![],
            index: 0,
            owner: 0,
        };
        lang::set_code("zh-CN");
        for (base, action) in rx {
            if base == 0 {
                let _ = notify.send("请先载入单人游戏".into());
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
                    let _ = notify.send("请先停用独立版 WorldSmith 并重启游戏".into());
                    continue;
                }
                let Some(g) = locate::verified_host(base) else {
                    let _ = notify.send("未识别受支持的游戏版本或尚未进入游戏".into());
                    continue;
                };
                gamethread::install(&g);
                scriptthread::install(&g);
                attached = Some(g);
            }
            if let Some(g) = &attached {
                if g.base != base || ctx.game_base() != base {
                    let _ = notify.send("游戏版本已切换，请重新载入插件".into());
                    continue;
                }
                if let Action::Park(v) | Action::Claim(v) = action {
                    if ctx.current_vehicle() != Some(v) {
                        let _ = notify.send("请坐进目标车辆后再操作".into());
                        continue;
                    }
                }
                let out =
                    std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| state.run(g, action)));
                let message = match out {
                    Ok(Ok(v)) | Ok(Err(v)) => v,
                    Err(_) => "操作中断，请重新进入存档后再试".into(),
                };
                let _ = notify.send(message);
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
        thread: worker,
    });
    menu.on_action(
        "将当前车辆存入原生车库",
        "坐进车内，存入当前角色的空车位。要用游戏手机叫车，请设为个人载具。",
        move || dispatch(ctx, Action::Park(ctx.current_vehicle().unwrap_or(0))),
    );
    menu.on_action(
        "设为手机个人载具",
        "认领当前车辆为活动私车，原活动车辆自动回库。",
        move || dispatch(ctx, Action::Claim(ctx.current_vehicle().unwrap_or(0))),
    );
    menu.on_action(
        "查看车库车辆",
        "从当前存档重新读取车位。",
        move || dispatch(ctx, Action::Refresh),
    );
    menu.on_action(
        "上一辆",
        "查看上一辆已停放车辆。",
        move || dispatch(ctx, Action::Prev),
    );
    menu.on_action(
        "下一辆",
        "查看下一辆已停放车辆。",
        move || dispatch(ctx, Action::Next),
    );
    menu.on_action(
        "召唤选中的车辆",
        "按原生车辆记录叫到身边，原活动车辆回库。",
        move || dispatch(ctx, Action::Call),
    );
    Ok(())
}
fn tick(ctx: PluginContext) {
    if let Some(w) = WORKER.lock().unwrap().as_ref() {
        for text in w.result.try_iter() {
            ctx.notify("我的车库", "", &text);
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
    name:"我的车库", version:"1.0.0", author:"A-FEI- · worldsmith by worldsmithh",
    description:"原生车库与游戏手机叫车 · worldsmith by worldsmithh",
    init:init, tick:Some(tick), shutdown:Some(shutdown),
}
