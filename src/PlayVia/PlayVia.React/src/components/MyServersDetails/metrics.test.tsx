import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { ContentUploadForm } from './ContentUploadForm'
import type { ServerStatisticDto } from '../../api/generated/models'
import { checkArchive } from '../../utils/server-content'
import { StatisticTile } from './LiveGameStatisticsCard'
import { MetricHistoryChart } from './MetricHistoryChart'

afterEach(cleanup)

function statistic(
  overrides: Partial<ServerStatisticDto> & { key: string },
): ServerStatisticDto {
  const { key, ...rest } = overrides
  return {
    feature: {
      key,
      name: key,
      description: '',
      category: 'metrics',
      kind: 'query',
      displayOrder: 1,
      implemented: true,
      versionSupport: 'verified',
      availability: 'available',
      reason: null,
      unit: 'ticks/s',
      requiresRunningServer: true,
    },
    state: 'available',
    value: null,
    maximum: null,
    items: [],
    message: null,
    observedAt: null,
    ...rest,
  }
}

describe('StatisticTile', () => {
  it('shows reported values with their unit and maximum', () => {
    render(<StatisticTile statistic={statistic({ key: 'tps', value: 19.5 })} />)
    expect(screen.getByTestId('statistic-tps').textContent).toContain(
      '19.5ticks/s',
    )
    cleanup()
    render(
      <StatisticTile
        statistic={statistic({ key: 'player-count', value: 3, maximum: 8 })}
      />,
    )
    expect(screen.getByTestId('statistic-player-count').textContent).toContain(
      '3 / 8',
    )
  })

  it('lists player names from a list feature', () => {
    render(
      <StatisticTile
        statistic={statistic({
          key: 'player-list',
          value: 2,
          items: ['Steve', 'Alex'],
        })}
      />,
    )
    expect(screen.getByText('Steve')).toBeTruthy()
    expect(screen.getByText('Alex')).toBeTruthy()
  })

  it('never shows a number for unsupported or unavailable statistics', () => {
    render(
      <StatisticTile
        statistic={statistic({
          key: 'loaded-chunks',
          state: 'unsupported',
          value: 42,
          message: 'Minecraft commands do not report loaded chunks.',
        })}
      />,
    )
    const tile = screen.getByTestId('statistic-loaded-chunks')
    expect(tile.textContent).toContain('Not supported')
    expect(tile.textContent).toContain('do not report loaded chunks')
    expect(tile.textContent).not.toContain('42')
  })
})

describe('MetricHistoryChart', () => {
  it('draws recorded samples and leaves gaps where none were recorded', () => {
    const from = '2026-10-27T12:00:00Z'
    const to = '2026-10-28T12:00:00Z'
    const { container } = render(
      <MetricHistoryChart
        from={from}
        to={to}
        unit="players"
        label="Players online"
        sampleIntervalSeconds={300}
        points={[
          { observedAt: '2026-10-28T08:00:00Z', value: 2 },
          { observedAt: '2026-10-28T08:05:00Z', value: 3 },
          { observedAt: '2026-10-28T08:10:00Z', value: 4 },
          // A two-hour silence, then an isolated sample.
          { observedAt: '2026-10-28T10:10:00Z', value: 1 },
        ]}
      />,
    )

    expect(screen.getByRole('img').getAttribute('aria-label')).toContain(
      '4 observations',
    )
    expect(container.querySelectorAll('polyline')).toHaveLength(1)
    expect(
      container.querySelector('polyline')!.getAttribute('points')!.split(' '),
    ).toHaveLength(3)
    expect(container.querySelectorAll('circle')).toHaveLength(1)
  })

  it('formats values with the metric formatter', () => {
    render(
      <MetricHistoryChart
        from="2026-10-27T12:00:00Z"
        to="2026-10-28T12:00:00Z"
        unit="bytes"
        label="Memory usage"
        sampleIntervalSeconds={300}
        formatValue={(value) => `${value / 1000} kB`}
        points={[{ observedAt: '2026-10-28T08:00:00Z', value: 4000 }]}
      />,
    )
    // The y-axis ticks use the formatter.
    expect(screen.getByText('0 kB')).toBeTruthy()
    expect(screen.getAllByText(/ kB$/).length).toBeGreaterThan(1)
  })
})

describe('content uploads', () => {
  const limits = {
    maxArchiveBytes: 1000,
    maxTotalUncompressedBytes: 5000,
    maxEntryCount: 10,
  }

  it('reports invalid files before uploading', () => {
    expect(checkArchive(new File(['x'], 'mod.jar'), limits)).toBe(
      'Choose a .zip archive.',
    )
    expect(
      checkArchive(new File([new Uint8Array(2000)], 'mods.zip'), limits),
    ).toContain('larger than')
    expect(checkArchive(new File(['x'], 'mods.zip'), limits)).toBeNull()
  })

  it('shows the problem and blocks submission', () => {
    const onUpload = vi.fn(() => Promise.resolve())
    render(
      <ContentUploadForm
        label="Upload mods"
        limits={limits}
        disabled={false}
        busy={false}
        onUpload={onUpload}
      />,
    )

    fireEvent.change(screen.getByLabelText('Upload mods'), {
      target: { files: [new File(['x'], 'evil.sh')] },
    })

    expect(screen.getByRole('alert').textContent).toBe('Choose a .zip archive.')
    expect(
      (
        screen.getByRole('button', {
          name: 'Upload and validate',
        }) as HTMLButtonElement
      ).disabled,
    ).toBe(true)
    expect(onUpload).not.toHaveBeenCalled()
  })
})
