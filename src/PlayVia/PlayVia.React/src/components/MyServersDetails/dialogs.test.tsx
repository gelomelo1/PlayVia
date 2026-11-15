import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { BackupDecisionDialog } from './BackupDecisionDialog'
import { ShutdownDialog } from './ShutdownDialog'

afterEach(cleanup)

function renderBackupDialog() {
  const onConfirm = vi.fn()
  render(
    <BackupDecisionDialog
      open
      title="Activate sodium.jar?"
      consequences="The mod is moved into the active mods folder."
      confirmLabel="Activate"
      onConfirm={onConfirm}
      onClose={vi.fn()}
    />,
  )
  return onConfirm
}

describe('BackupDecisionDialog', () => {
  it('labels the backup as a mock', () => {
    renderBackupDialog()
    expect(
      screen.getByText(/Mock: backups are not implemented yet/),
    ).toBeTruthy()
  })

  it('requires a second confirmation when no backup is requested', () => {
    const onConfirm = renderBackupDialog()

    fireEvent.click(screen.getByRole('button', { name: 'Activate' }))

    expect(onConfirm).not.toHaveBeenCalled()
    expect(screen.getByText('Continue without a backup?')).toBeTruthy()
    expect(
      screen.getByText(/No backup has been requested. The mod is moved/),
    ).toBeTruthy()

    fireEvent.click(
      screen.getByRole('button', { name: 'Continue without backup' }),
    )
    expect(onConfirm).toHaveBeenCalledWith({
      backupRequested: false,
      proceedWithoutBackup: true,
    })
  })

  it('submits a requested backup without the extra warning', () => {
    const onConfirm = renderBackupDialog()

    fireEvent.click(screen.getByRole('checkbox'))
    fireEvent.click(screen.getByRole('button', { name: 'Activate' }))

    expect(onConfirm).toHaveBeenCalledWith({
      backupRequested: true,
      proceedWithoutBackup: false,
    })
    expect(screen.queryByText('Continue without a backup?')).toBeNull()
  })
})

describe('ShutdownDialog', () => {
  const actions = {
    gracefulShutdownSupported: true,
    shutdownCountdownSupported: false,
    shutdownNotice: null,
    shutdownWarningSeconds: 300,
    gracefulStopTimeoutSeconds: 60,
    maxWarningMessageLength: 120,
  }

  it('offers a warned, an immediate graceful and a forced shutdown', () => {
    render(
      <ShutdownDialog
        kind="stop"
        serverName="Alpha"
        actions={actions}
        onConfirm={vi.fn()}
        onClose={vi.fn()}
      />,
    )

    // Graceful without a warning is the default and is not a kill.
    expect(
      (screen.getByLabelText(/Gracefully, now/) as HTMLInputElement).checked,
    ).toBe(true)
    expect(screen.getByText(/waits up to 60 seconds/)).toBeTruthy()
    expect(screen.getByText(/Unsaved game progress can be lost/)).toBeTruthy()
    const warned = screen.getByLabelText(
      /Gracefully, after a 5-minute warning/,
    ) as HTMLInputElement
    expect(warned.disabled).toBe(true)
    expect(screen.getByText(/cannot broadcast in-game messages/)).toBeTruthy()
  })

  it('sends the chosen mode, countdown and warning message', () => {
    const onConfirm = vi.fn()
    const { rerender } = render(
      <ShutdownDialog
        kind="restart"
        serverName="Alpha"
        actions={{ ...actions, shutdownCountdownSupported: true }}
        purpose="The MOTD needs a restart."
        onConfirm={onConfirm}
        onClose={vi.fn()}
      />,
    )
    expect(screen.getByText('The MOTD needs a restart.')).toBeTruthy()

    fireEvent.click(
      screen.getByRole('button', { name: 'Restart gracefully now' }),
    )
    expect(onConfirm).toHaveBeenLastCalledWith('restart', {
      mode: 'graceful',
      warnPlayers: false,
    })

    fireEvent.click(screen.getByLabelText(/Gracefully, after a 5-minute/))
    fireEvent.change(screen.getByPlaceholderText(/Back in a few minutes/), {
      target: { value: '  New map  ' },
    })
    fireEvent.click(
      screen.getByRole('button', { name: 'Restart in 5 minutes' }),
    )
    expect(onConfirm).toHaveBeenLastCalledWith('restart', {
      mode: 'graceful',
      warnPlayers: true,
      warningMessage: 'New map',
    })

    rerender(
      <ShutdownDialog
        kind="stop"
        serverName="Alpha"
        actions={actions}
        onConfirm={onConfirm}
        onClose={vi.fn()}
      />,
    )
    fireEvent.click(screen.getByLabelText(/Force \(fallback\)/))
    fireEvent.click(screen.getByRole('button', { name: 'Force stop' }))
    expect(onConfirm).toHaveBeenLastCalledWith('stop', {
      mode: 'immediate',
      warnPlayers: false,
    })
  })

  it('rejects warning messages with control characters before sending', () => {
    render(
      <ShutdownDialog
        kind="restart"
        serverName="Alpha"
        actions={{ ...actions, shutdownCountdownSupported: true }}
        onConfirm={vi.fn()}
        onClose={vi.fn()}
      />,
    )
    fireEvent.click(screen.getByLabelText(/Gracefully, after a 5-minute/))
    fireEvent.change(screen.getByPlaceholderText(/Back in a few minutes/), {
      // The game's own rules (such as formatting codes) are checked by the backend.
      target: { value: 'line\u0007bell' },
    })
    expect(
      (
        screen.getByRole('button', {
          name: 'Restart in 5 minutes',
        }) as HTMLButtonElement
      ).disabled,
    ).toBe(true)
  })
})
