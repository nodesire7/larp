// Inventory item and garage conventions from worldsmith by worldsmithh (GPL-3.0-or-later).
use crate::garage::{self, Item};
use std::{collections::HashMap, sync::LazyLock};

pub type Key = [u8; 16];
static MODELS: LazyLock<HashMap<u32, &'static str>> = LazyLock::new(|| {
    include_str!("vehicle-names.txt")
        .lines()
        .map(str::trim)
        .map(|name| {
            (
                garage::joaat(&format!("vehiclespec_{name}_base_spec_item")),
                name,
            )
        })
        .collect()
});
static PLACES: LazyLock<HashMap<u32, &'static str>> = LazyLock::new(|| {
    include_str!("property-names.tsv")
        .lines()
        .filter_map(|line| {
            let (hash, name) = line.split_once('\t')?;
            Some((u32::from_str_radix(hash, 16).ok()?, name.trim()))
        })
        .collect()
});

pub struct Destination {
    pub key: Key,
    pub place: garage::Garage,
    pub label: String,
    pub free: Option<u32>,
}
pub struct Car {
    pub item: Item,
    pub active: bool,
    pub parked: bool,
    pub label: String,
}
pub struct Roster {
    pub garages: Vec<Destination>,
    pub cars: Vec<Car>,
}
impl Roster {
    pub fn read(all: &[Item]) -> Self {
        let mut garages = Vec::new();
        for place in garage::garages(all) {
            let Some(item) = all.iter().find(|i| i.ptr == place.item) else {
                continue;
            };
            let label = PLACES
                .get(&place.property)
                .map(|s| s.to_string())
                .unwrap_or_else(|| format!("车库 {:08X}", place.property));
            let free = garage::shown_spots(place.spots).find(|n| {
                let slot = garage::joaat(&format!("slotid_vehicle_{n}"));
                !all.iter().any(|i| i.parent == place.item && i.slot == slot)
            });
            garages.push(Destination {
                key: item.key,
                place,
                label,
                free,
            });
        }
        garages.sort_by(|a, b| a.label.cmp(&b.label).then(a.key.cmp(&b.key)));
        let storage = all.iter().find(|i| i.hash == garage::PERSONAL_STORAGE);
        let mut cars = Vec::new();
        for item in garage::cars(all) {
            let place = garages.iter().find(|d| d.place.item == item.parent);
            let active = storage.is_some_and(|s| s.ptr == item.parent);
            let location = place.map(|d| d.label.as_str()).unwrap_or(if active {
                "活动个人载具"
            } else {
                "其他车辆记录"
            });
            let name = MODELS
                .get(&item.hash)
                .map(|s| s.to_string())
                .unwrap_or_else(|| format!("{:08X}", item.hash));
            cars.push(Car {
                item,
                active,
                parked: place.is_some(),
                label: format!("{name} · {location}"),
            });
        }
        cars.sort_by(|a, b| a.label.cmp(&b.label).then(a.item.key.cmp(&b.item.key)));
        Self { garages, cars }
    }
    pub fn target(&self, selected: Option<Key>) -> Option<&Destination> {
        match self.garages.as_slice() {
            [only] if selected.is_none() => Some(only),
            garages => garages.iter().find(|d| Some(d.key) == selected),
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    fn item(id: u8, parent: u8, hash: u32, slot: u32) -> Item {
        Item {
            ptr: id as u64,
            key: [id; 16],
            parent: parent as u64,
            hash,
            slot,
        }
    }
    #[test]
    fn active_only_and_existing_parked_records() {
        let slot = garage::joaat("slotid_vehicle_0");
        let mut items = vec![
            item(1, 0, garage::PERSONAL_STORAGE, 0),
            item(2, 1, 123, slot),
        ];
        let active_only = Roster::read(&items);
        assert_eq!(active_only.cars.len(), 1);
        assert!(active_only.cars[0].label.contains("活动个人载具"));
        items.extend([
            item(3, 0, 17, 0),
            item(4, 3, 1, 0),
            item(5, 4, garage::joaat("garage_01"), 0),
        ]);
        assert_eq!(Roster::read(&items).target(None).unwrap().free, Some(0));
        items.push(item(6, 5, 124, slot));
        let roster = Roster::read(&items);
        assert_eq!(roster.cars.len(), 2);
        assert!(
            roster
                .cars
                .iter()
                .any(|c| c.parked && c.item.key == [6; 16])
        );
        assert!(roster.target(None).unwrap().free.is_none());
        items.push(item(7, 4, garage::joaat("garage_02"), 0));
        let roster = Roster::read(&items);
        assert!(roster.target(None).is_none());
        assert_eq!(roster.target(Some([7; 16])).unwrap().free, Some(1));
        assert!(roster.target(Some([8; 16])).is_none());
    }
}
