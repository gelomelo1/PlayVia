import type { FeatureKind, ServerFeatureDto } from '../api/generated/models'

export function findFeature(
  features: ServerFeatureDto[],
  key: string,
): ServerFeatureDto | undefined {
  return features.find((feature) => feature.key === key)
}

/**
 * Registry features of one kind in the backend's stable display order. The
 * order never depends on support, availability or response order.
 */
export function featuresOfKind(
  features: ServerFeatureDto[],
  kind: FeatureKind,
): ServerFeatureDto[] {
  return features
    .filter((feature) => feature.kind === kind)
    .sort(
      (a, b) => a.displayOrder - b.displayOrder || a.key.localeCompare(b.key),
    )
}
