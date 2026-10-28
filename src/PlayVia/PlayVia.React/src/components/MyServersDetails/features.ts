import type { ServerFeatureDto } from '../../api/generated/models'

export function findFeature(
  features: ServerFeatureDto[],
  key: string,
): ServerFeatureDto | undefined {
  return features.find((feature) => feature.key === key)
}
