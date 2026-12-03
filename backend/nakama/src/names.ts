// Display-name policy: short, ASCII letters/digits/underscore (prevents homoglyph impersonation),
// no impersonation of staff, and a small offensive-word filter with leetspeak normalisation.
// The word list is intentionally minimal here; production should add a maintained list per locale (incl. Hindi).

const RESERVED_NAMES = ['admin', 'moderator', 'mod', 'official', 'support', 'staff', 'system', 'lastbench', 'developer'];
const BLOCKED_SUBSTRINGS = ['fuck', 'shit', 'bitch', 'cunt', 'nigg', 'fag', 'rape', 'nazi', 'porn', 'slut', 'whore', 'chutiya', 'madarchod', 'bhenchod', 'randi', 'gaand'];

function normalizeForFilter(name: string): string {
  const map: { [k: string]: string } = { '0': 'o', '1': 'i', '3': 'e', '4': 'a', '5': 's', '7': 't', '8': 'b', '@': 'a', '$': 's', '_': '' };
  let out = '';
  const lower = name.toLowerCase();
  for (let i = 0; i < lower.length; i++) {
    const c = lower.charAt(i);
    out += map[c] !== undefined ? map[c] : c;
  }
  return out;
}

/** Returns null when valid, otherwise an error reason. */
function validateDisplayName(name: any): string | null {
  if (typeof name !== 'string') return 'name must be text';
  if (name.length < 3 || name.length > 16) return 'name must be 3-16 characters';
  if (!/^[A-Za-z0-9_]+$/.test(name)) return 'use letters, numbers and _ only';
  const norm = normalizeForFilter(name);
  for (let i = 0; i < RESERVED_NAMES.length; i++) if (norm === RESERVED_NAMES[i] || norm.indexOf(RESERVED_NAMES[i]) === 0) return 'name is reserved';
  for (let i = 0; i < BLOCKED_SUBSTRINGS.length; i++) if (norm.indexOf(BLOCKED_SUBSTRINGS[i]) >= 0) return 'name not allowed';
  return null;
}
