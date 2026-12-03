// Cosmetic catalog. Items only change appearance; there is no field that could affect gameplay.
// Prices are in soft currency earned by playing. No loot boxes, no randomised rewards, no real-money items in MVP.

type CosmeticSlot = 'character' | 'hat' | 'outfit' | 'backpack' | 'emote' | 'trail';

interface CatalogItem {
  id: string;
  slot: CosmeticSlot;
  priceCoins: number;
  unlockLevel: number;
  isDefault: boolean;
}

const CATALOG: CatalogItem[] = [
  // Five original characters. Two free from the start, two unlocked by playing, one buyable with coins.
  { id: 'char_tara', slot: 'character', priceCoins: 0, unlockLevel: 1, isDefault: true },
  { id: 'char_bunty', slot: 'character', priceCoins: 0, unlockLevel: 1, isDefault: true },
  { id: 'char_mihir', slot: 'character', priceCoins: 0, unlockLevel: 3, isDefault: false },
  { id: 'char_simran', slot: 'character', priceCoins: 0, unlockLevel: 5, isDefault: false },
  { id: 'char_arjun', slot: 'character', priceCoins: 600, unlockLevel: 1, isDefault: false },
  { id: 'hat_paper_crown', slot: 'hat', priceCoins: 0, unlockLevel: 1, isDefault: true },
  { id: 'hat_exam_visor', slot: 'hat', priceCoins: 250, unlockLevel: 2, isDefault: false },
  { id: 'hat_lab_goggles', slot: 'hat', priceCoins: 400, unlockLevel: 4, isDefault: false },
  { id: 'outfit_uniform_blue', slot: 'outfit', priceCoins: 0, unlockLevel: 1, isDefault: true },
  { id: 'outfit_sports_day', slot: 'outfit', priceCoins: 500, unlockLevel: 3, isDefault: false },
  { id: 'outfit_annual_function', slot: 'outfit', priceCoins: 900, unlockLevel: 8, isDefault: false },
  { id: 'backpack_tiffin', slot: 'backpack', priceCoins: 300, unlockLevel: 2, isDefault: false },
  { id: 'emote_wave', slot: 'emote', priceCoins: 0, unlockLevel: 1, isDefault: true },
  { id: 'emote_proxy_attendance', slot: 'emote', priceCoins: 200, unlockLevel: 1, isDefault: false },
  { id: 'trail_chalk_dust', slot: 'trail', priceCoins: 700, unlockLevel: 6, isDefault: false },
];

function findCatalogItem(id: string): CatalogItem | null {
  for (let i = 0; i < CATALOG.length; i++) if (CATALOG[i].id === id) return CATALOG[i];
  return null;
}

function defaultItemIds(): string[] {
  const out: string[] = [];
  for (let i = 0; i < CATALOG.length; i++) if (CATALOG[i].isDefault) out.push(CATALOG[i].id);
  return out;
}

/** Items a player owns implicitly through level (level unlocks are free). */
function isLevelUnlocked(item: CatalogItem, level: number): boolean {
  return item.priceCoins === 0 && level >= item.unlockLevel;
}
