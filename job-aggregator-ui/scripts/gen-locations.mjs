// Builds src/app/features/jobs/data/locations.ts from the backend's single location list
// (../src/JobAggregator.Application/Locations/locations.json). Run: npm run gen:locations
import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const source = resolve(here, '../../src/JobAggregator.Application/Locations/locations.json');
const target = resolve(here, '../src/app/features/jobs/data/locations.ts');

const { provinces } = JSON.parse(readFileSync(source, 'utf8'));
const list = provinces.map((p) => ({
  province: p.name,
  districts: (p.districts ?? []).map((d) => d.name),
}));
const header =
  '// Generated from src/JobAggregator.Application/Locations/locations.json by `npm run gen:locations`. Do not edit.\n';
writeFileSync(target, `${header}export const LOCATIONS = ${JSON.stringify(list, null, 2)};\n`);
console.log(`locations.ts: ${list.length} provinces`);