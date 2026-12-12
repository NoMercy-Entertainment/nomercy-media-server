import { describe, expect, it } from 'vitest';

import { loadContract } from './contract.js';
import { emitKindsCsharp, emitKindsKotlin, emitKindsTypescript } from './emit-kinds.js';

const kinds = [
  { name: 'music', summary: 'Lives with the music library.', topLevel: false },
  { name: 'addon', summary: 'Stands on its own.', topLevel: true },
] as const;

describe('the generated plugin kind vocabulary', () => {
  it('writes one C# constant per kind and the list of all of them', () => {
    const source = emitKindsCsharp([...kinds]);
    expect(source).toContain('public static partial class PluginKind');
    expect(source).toContain('public const string Music = "music";');
    expect(source).toContain('public const string Addon = "addon";');
    expect(source).toContain('public static readonly string[] All = [Music, Addon];');
  });

  it('writes a TypeScript tuple clients can narrow with', () => {
    const source = emitKindsTypescript([...kinds]);
    expect(source).toContain("export const PluginKinds = ['music', 'addon'] as const;");
    expect(source).toContain('export type PluginKind = (typeof PluginKinds)[number];');
    expect(source).toContain("export const PluginTopLevelKinds: readonly PluginKind[] = ['addon'];");
  });

  it('writes Kotlin constants and sets', () => {
    const source = emitKindsKotlin([...kinds]);
    expect(source).toContain('const val MUSIC = "music"');
    expect(source).toContain('val ALL: Set<String> = setOf(\n        MUSIC,\n        ADDON,\n    )');
    expect(source).toContain('val TOP_LEVEL: Set<String> = setOf(\n        ADDON,\n    )');
  });

  it('declares every kind the slot table uses, and nothing else', () => {
    const contract = loadContract();
    const declared: string[] = contract.kinds.map(kind => kind.name).sort();
    const used: string[] = [...new Set(contract.slots.map(slot => slot.kind))].sort();
    expect(declared).toEqual(used);
  });
});
