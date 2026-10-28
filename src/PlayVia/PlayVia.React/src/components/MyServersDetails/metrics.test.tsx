import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { ContentUploadForm } from './ContentUploadForm'
import { MetricTile } from './MyServersGeneralSection'
import { PlayerHistoryChart } from './PlayerHistoryChart'
import { checkArchive } from './content-utils'

afterEach(cleanup)

describe('MetricTile', () => {
  it('shows reported values with their unit', () => {
    render(
      <MetricTile
        metric={{
          key: 'tps',
          label: 'Server TPS',
          unit: 'ticks/s',
          state: 'available',
          value: 19.5,
          message: null,
          observedAt: null,
        }}
      />,
    )
    expect(screen.getByTestId('metric-tps').textContent).toContain(
      '19.5ticks/s',
    )
  })

  it('never shows a number for unsupported or unavailable metrics', () => {
    render(
      <MetricTile
        metric={{
          key: 'loaded-chunks',
          label: 'Loaded chunks',
          unit: 'chunks',
          state: 'unsupported',
          value: 42,
          message: 'Minecraft commands do not report loaded chunks.',
          observedAt: null,
        }}
      />,
    )
    const tile = screen.getByTestId('metric-loaded-chunks')
    expect(tile.textContent).toContain('Not supported')
    expect(tile.textContent).toContain('do not report loaded chunks')
    expect(tile.textContent).not.toContain('42')
  })
})

describe('PlayerHistoryChart', () => {
  it('draws recorded samples and leaves gaps where none were recorded', () => {
    const from = '2026-10-27T12:00:00Z'
    const to = '2026-10-28T12:00:00Z'
    const { container } = render(
      <PlayerHistoryChart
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
