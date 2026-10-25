export interface TerminalLine {
  id: string
  time: string
  level: 'INFO' | 'WARN' | 'ERROR' | 'CMD'
  thread?: string
  message: string
}

export const TERMINAL_LOGS: TerminalLine[] = [
  {
    id: '1',
    time: '12:34:56',
    level: 'INFO',
    thread: 'Server thread',
    message: 'Starting minecraft server version 1.21.1',
  },
  {
    id: '2',
    time: '12:34:57',
    level: 'INFO',
    thread: 'Server thread',
    message: 'Loading properties',
  },
  {
    id: '3',
    time: '12:34:57',
    level: 'INFO',
    thread: 'Server thread',
    message: 'Default game type: SURVIVAL',
  },
  {
    id: '4',
    time: '12:34:57',
    level: 'INFO',
    thread: 'Server thread',
    message: 'Generating keypair',
  },
  {
    id: '5',
    time: '12:34:58',
    level: 'INFO',
    thread: 'Server thread',
    message: 'Starting Minecraft server on *:25565',
  },
  {
    id: '6',
    time: '12:34:59',
    level: 'INFO',
    thread: 'Server thread',
    message: 'Preparing level "world"',
  },
  {
    id: '7',
    time: '12:35:01',
    level: 'INFO',
    thread: 'Server thread',
    message: 'Done (3.241s)! For help, type "help"',
  },
  {
    id: '8',
    time: '12:35:01',
    level: 'INFO',
    thread: 'Server thread',
    message: 'RCON running on 0.0.0.0:25575',
  },
  {
    id: '9',
    time: '12:42:13',
    level: 'INFO',
    thread: 'User Authenticator #1',
    message: 'UUID of player Alex is 8d1f2cb4-a3e9-4f2b-9a3b-1c3d5e7f',
  },
  {
    id: '10',
    time: '12:42:13',
    level: 'INFO',
    thread: 'Server thread',
    message:
      'Alex[/192.168.1.42:55231] logged in with entity id 134 at (120.5, 64.0, -43.2)',
  },
  {
    id: '11',
    time: '12:42:14',
    level: 'INFO',
    thread: 'Server thread',
    message: 'Alex joined the game',
  },
  {
    id: '12',
    time: '12:51:22',
    level: 'WARN',
    thread: 'Server thread',
    message:
      "Can't keep up! Is the server overloaded? Running 1248ms or 24 ticks behind",
  },
  {
    id: '13',
    time: '12:58:00',
    level: 'INFO',
    thread: 'Server thread',
    message: 'Saving the game (this may take a moment!)',
  },
  {
    id: '14',
    time: '12:58:01',
    level: 'INFO',
    thread: 'Server thread',
    message: 'Saved the game',
  },
  {
    id: '15',
    time: '13:10:05',
    level: 'INFO',
    thread: 'Server thread',
    message: 'Alex lost connection: Disconnected',
  },
  {
    id: '16',
    time: '13:10:05',
    level: 'INFO',
    thread: 'Server thread',
    message: 'Alex left the game',
  },
]
