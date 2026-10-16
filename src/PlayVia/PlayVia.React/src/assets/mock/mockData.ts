export type ServerStatus =
  'running' | 'stopped' | 'starting' | 'stopping' | 'deploying' | 'error'
export type Provider = 'aws' | 'azure' | 'local'

export type ConfigFieldType =
  'text' | 'number' | 'checkbox' | 'select' | 'radio' | 'slider' | 'textarea'

export interface SelectOption {
  label: string
  value: string | number
}

export interface ConfigField {
  id: string
  label: string
  type: ConfigFieldType
  value: string | number | boolean
  section: string
  placeholder?: string
  options?: SelectOption[]
  min?: number
  max?: number
  step?: number
  hint?: string
}

export interface Server {
  id: string
  name: string
  gameId: string
  status: ServerStatus
  provider: Provider
  region?: string
  version: string
  createdAt: string
  ip: string
  port: number
  players: { current: number; max: number }
  uptime?: string
  monthlyCost?: number
  instanceType?: string
}

export interface TerminalLine {
  id: string
  time: string
  level: 'INFO' | 'WARN' | 'ERROR' | 'CMD'
  thread?: string
  message: string
}

export const MINECRAFT_CONFIG: ConfigField[] = [
  {
    id: 'server-name',
    label: 'Server Name',
    type: 'text',
    value: 'My Survival Server',
    section: 'Basic Settings',
    placeholder: 'Enter server name',
  },
  {
    id: 'motd',
    label: 'Message of the Day',
    type: 'textarea',
    value: 'Welcome to My Survival Server!\nPowered by PlayVia',
    section: 'Basic Settings',
    placeholder: 'Shown in the multiplayer server list',
  },
  {
    id: 'max-players',
    label: 'Maximum Players',
    type: 'slider',
    value: 20,
    section: 'Gameplay',
    min: 1,
    max: 100,
    step: 1,
    hint: 'Maximum number of simultaneous players',
  },
  {
    id: 'difficulty',
    label: 'Difficulty',
    type: 'select',
    value: 'normal',
    section: 'Gameplay',
    options: [
      { label: 'Peaceful', value: 'peaceful' },
      { label: 'Easy', value: 'easy' },
      { label: 'Normal', value: 'normal' },
      { label: 'Hard', value: 'hard' },
    ],
  },
  {
    id: 'gamemode',
    label: 'Default Game Mode',
    type: 'radio',
    value: 'survival',
    section: 'Gameplay',
    options: [
      { label: 'Survival', value: 'survival' },
      { label: 'Creative', value: 'creative' },
      { label: 'Adventure', value: 'adventure' },
      { label: 'Spectator', value: 'spectator' },
    ],
  },
  {
    id: 'pvp',
    label: 'PvP Combat',
    type: 'checkbox',
    value: true,
    section: 'Gameplay',
    hint: 'Allow players to attack each other',
  },
  {
    id: 'hardcore',
    label: 'Hardcore Mode',
    type: 'checkbox',
    value: false,
    section: 'Gameplay',
    hint: 'Players are banned on death',
  },
  {
    id: 'force-gamemode',
    label: 'Force Gamemode on Join',
    type: 'checkbox',
    value: false,
    section: 'Gameplay',
  },
  {
    id: 'level-name',
    label: 'World Name',
    type: 'text',
    value: 'world',
    section: 'World',
  },
  {
    id: 'level-seed',
    label: 'World Seed',
    type: 'text',
    value: '',
    section: 'World',
    placeholder: 'Leave empty for a random seed',
  },
  {
    id: 'level-type',
    label: 'World Type',
    type: 'select',
    value: 'DEFAULT',
    section: 'World',
    options: [
      { label: 'Default', value: 'DEFAULT' },
      { label: 'Flat', value: 'FLAT' },
      { label: 'Large Biomes', value: 'LARGEBIOMES' },
      { label: 'Amplified', value: 'AMPLIFIED' },
    ],
  },
  {
    id: 'spawn-animals',
    label: 'Spawn Animals',
    type: 'checkbox',
    value: true,
    section: 'World',
  },
  {
    id: 'spawn-monsters',
    label: 'Spawn Monsters',
    type: 'checkbox',
    value: true,
    section: 'World',
  },
  {
    id: 'spawn-npcs',
    label: 'Spawn NPCs (Villagers)',
    type: 'checkbox',
    value: true,
    section: 'World',
  },
  {
    id: 'view-distance',
    label: 'View Distance (chunks)',
    type: 'slider',
    value: 10,
    section: 'Performance',
    min: 2,
    max: 32,
    step: 1,
    hint: 'Higher values use more CPU and memory',
  },
  {
    id: 'simulation-distance',
    label: 'Simulation Distance (chunks)',
    type: 'slider',
    value: 10,
    section: 'Performance',
    min: 2,
    max: 32,
    step: 1,
  },
  {
    id: 'max-tick-time',
    label: 'Max Tick Time (ms)',
    type: 'number',
    value: 60000,
    section: 'Performance',
    min: -1,
    hint: 'Watchdog timeout. Set to -1 to disable.',
  },
  {
    id: 'whitelist',
    label: 'Enable Whitelist',
    type: 'checkbox',
    value: false,
    section: 'Advanced',
    hint: 'Only whitelisted players can join',
  },
  {
    id: 'online-mode',
    label: 'Online Mode (Mojang Auth)',
    type: 'checkbox',
    value: true,
    section: 'Advanced',
    hint: 'Verify player identities with Mojang',
  },
  {
    id: 'rcon-enabled',
    label: 'Enable RCON',
    type: 'checkbox',
    value: true,
    section: 'Advanced',
  },
  {
    id: 'jvm-args',
    label: 'Additional JVM Arguments',
    type: 'textarea',
    value: '-Xms1G -Xmx4G -XX:+UseG1GC',
    section: 'Advanced',
    placeholder: 'JVM startup arguments',
  },
]

export const SERVERS: Server[] = [
  {
    id: 'srv-001',
    name: 'Survival HQ',
    gameId: 'minecraft',
    status: 'running',
    provider: 'aws',
    region: 'us-east-1',
    version: '1.21.1',
    createdAt: '2024-09-12T10:30:00Z',
    ip: '54.204.83.117',
    port: 25565,
    players: { current: 7, max: 20 },
    uptime: '14d 6h 32m',
    monthlyCost: 28.5,
    instanceType: 't3.medium',
  },
  {
    id: 'srv-002',
    name: 'Viking Realm',
    gameId: 'valheim',
    status: 'stopped',
    provider: 'local',
    version: '0.218.15',
    createdAt: '2024-08-22T15:00:00Z',
    ip: '192.168.1.50',
    port: 2456,
    players: { current: 0, max: 10 },
    monthlyCost: 0,
  },
  {
    id: 'srv-003',
    name: 'Dino Park Alpha',
    gameId: 'ark',
    status: 'running',
    provider: 'azure',
    region: 'eastus',
    version: '358.23',
    createdAt: '2024-09-01T08:15:00Z',
    ip: '20.121.44.209',
    port: 7777,
    players: { current: 3, max: 30 },
    uptime: '26d 4h 12m',
    monthlyCost: 52.8,
    instanceType: 'Standard_D2s_v3',
  },
]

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
