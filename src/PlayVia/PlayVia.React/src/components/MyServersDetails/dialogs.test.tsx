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
  }

  it('explains both modes and disables an unsupported countdown', () => {
    render(
      <ShutdownDialog
        kind="stop"
        serverName="Alpha"
        actions={actions}
        onConfirm={vi.fn()}
        onClose={vi.fn()}
      />,
    )

    expect(screen.getByText(/can save and close/)).toBeTruthy()
    expect(screen.getByText(/Unsaved game progress can be lost/)).toBeTruthy()
    const countdown = screen.getByRole('checkbox') as HTMLInputElement
    expect(countdown.disabled).toBe(true)
    expect(screen.getByText(/cannot broadcast in-game messages/)).toBeTruthy()
  })

  it('sends the selected mode and countdown', () => {
    const onConfirm = vi.fn()
    const { rerender } = render(
      <ShutdownDialog
        kind="restart"
        serverName="Alpha"
        actions={{ ...actions, shutdownCountdownSupported: true }}
        onConfirm={onConfirm}
        onClose={vi.fn()}
      />,
    )
    fireEvent.click(screen.getByRole('checkbox'))
    fireEvent.click(screen.getByRole('button', { name: 'Restart gracefully' }))
    expect(onConfirm).toHaveBeenLastCalledWith('restart', {
      mode: 'graceful',
      warnPlayers: true,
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
    fireEvent.click(screen.getByLabelText(/Immediate/))
    fireEvent.click(screen.getByRole('button', { name: 'Stop immediately' }))
    expect(onConfirm).toHaveBeenLastCalledWith('stop', {
      mode: 'immediate',
      warnPlayers: false,
    })
  })
})
