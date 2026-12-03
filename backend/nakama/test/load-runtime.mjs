// Loads build/index.js (the exact file Nakama runs) into an isolated VM context so its global functions
// can be unit-tested. A small fake of the nk APIs used by pure helpers is provided.
import { readFileSync } from 'node:fs';
import { createHmac, randomUUID } from 'node:crypto';
import vm from 'node:vm';

export function fakeNk() {
  return {
    base64UrlEncode(data, padding) {
      const buf = typeof data === 'string' ? Buffer.from(data, 'utf8') : Buffer.from(data);
      let s = buf.toString('base64').replace(/\+/g, '-').replace(/\//g, '_');
      return padding === false ? s.replace(/=+$/, '') : s;
    },
    hmacSha256Hash(input, key) {
      const d = createHmac('sha256', key).update(input, 'utf8').digest();
      return d.buffer.slice(d.byteOffset, d.byteOffset + d.byteLength);
    },
    uuidv4: () => randomUUID(),
  };
}

export function loadRuntime() {
  const code = readFileSync(new URL('../build/index.js', import.meta.url), 'utf8');
  const context = vm.createContext({ Date, Math, JSON });
  vm.runInContext(code, context, { filename: 'build/index.js' });
  return context;
}
