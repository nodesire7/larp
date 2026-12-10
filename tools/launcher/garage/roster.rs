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
    pub name: String,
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
            let name = MODELS
                .get(&item.hash)
                .map(|s| s.to_string())
                .unwrap_or_else(|| format!("{:08X}", item.hash));
            cars.push(Car {
                item,
                active,
                parked: place.is_some(),
                name,
            });
        }
        cars.sort_by(|a, b| a.name.cmp(&b.name).then(a.item.key.cmp(&b.item.key)));
        Self { garages, cars }
    }
    pub fn garage(&self, key: Key, property: u32) -> Option<&Destination> {
        self.garages
            .iter()
            .find(|d| d.key == key && d.place.property == property)
    }
    pub fn car(&self, key: Key, model: u32) -> Option<&Car> {
        self.cars
            .iter()
            .find(|c| c.item.key == key && c.item.hash == model)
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
        assert!(active_only.cars[0].active);
        items.extend([
            item(3, 0, 17, 0),
            item(4, 3, 1, 0),
            item(5, 4, garage::joaat("garage_01"), 0),
        ]);
        assert_eq!(
            Roster::read(&items).garage([5; 16], 17).unwrap().free,
            Some(0)
        );
        items.push(item(6, 5, 124, slot));
        let roster = Roster::read(&items);
        assert_eq!(roster.cars.len(), 2);
        assert!(
            roster
                .cars
                .iter()
                .any(|c| c.parked && c.item.key == [6; 16])
        );
        assert!(roster.garage([5; 16], 17).unwrap().free.is_none());
        items.push(item(7, 4, garage::joaat("garage_02"), 0));
        let roster = Roster::read(&items);
        assert!(roster.car([2; 16], 124).is_none());
        assert!(roster.car([2; 16], 123).unwrap().active);
        assert_eq!(roster.garage([7; 16], 17).unwrap().free, Some(1));
        assert!(roster.garage([8; 16], 17).is_none());
    }
}
