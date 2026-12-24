import type { CommunityStageDto, LocalCommunityBuildDto, PresetSummary } from '@/api/types';

export interface LibraryRow {
  id: string;
  label: string;
  preset?: PresetSummary;
  stage?: CommunityStageDto;
}

export interface LibraryGroup {
  key: string;
  name: string;
  source: string;
  rows: LibraryRow[];
  build?: LocalCommunityBuildDto;
}

export const groupKey = (build: LocalCommunityBuildDto) => JSON.stringify([build.source, build.id]);

export function preferredRow(group: LibraryGroup) {
  return group.rows.find(row => row.preset?.isActive)
    ?? group.rows.find(row => row.preset && row.id === group.build?.lastStageId)
    ?? group.rows.find(row => row.preset)
    ?? group.rows.find(row => row.id === group.build?.lastStageId)
    ?? group.rows[0];
}

export function buildLibrary(presets: PresetSummary[], builds: LocalCommunityBuildDto[]): LibraryGroup[] {
  const remaining = new Map(presets.map(preset => [preset.name, preset]));
  const groups: LibraryGroup[] = [];
  for (const build of builds) {
    const rows = (build.stages ?? []).map(stage => {
      const preset = stage.presetName ? remaining.get(stage.presetName) : undefined;
      if (preset) remaining.delete(preset.name);
      return { id: stage.id, label: stage.name, preset, stage };
    });
    if (rows.length) groups.push({
      key: groupKey(build), name: build.name, source: build.sourceName, rows, build,
    });
  }
  for (const preset of remaining.values()) {
    groups.push({
      key: JSON.stringify(['preset', preset.name]), name: preset.name, source: preset.sourceSite || '本地',
      rows: [{ id: preset.name, label: preset.sourceVariantName || preset.name, preset }],
    });
  }
  return groups;
}
