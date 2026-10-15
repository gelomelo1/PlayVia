import type { Game } from '../../api/generated/models'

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

export const GAMES: Game[] = [
  {
    id: 'minecraft',
    name: 'Minecraft',
    description:
      'Build, explore, and survive in an infinite blocky world. Set up your own survival, creative, or minigame server.',
    tags: ['Survival', 'Sandbox', 'Creative', 'Multiplayer'],
    coverImage:
      'https://images.unsplash.com/photo-1759663176932-04c90aeec2b3?w=300&h=420&fit=crop&auto=format',
    bannerImage:
      'https://images.unsplash.com/photo-1759663176932-04c90aeec2b3?w=1400&h=360&fit=crop&auto=format',
    versions: ['1.21.1', '1.20.6', '1.20.4', '1.19.4', '1.18.2'],
    genre: 'Sandbox',
    officialDefinitionCount: 4,
    communityDefinitionCount: 28,
  },
  {
    id: 'valheim',
    name: 'Valheim',
    description:
      'A brutal exploration and survival game for 1–10 players set in a procedurally-generated Norse world.',
    tags: ['Survival', 'Viking', 'Co-op', 'Open World'],
    coverImage:
      'https://images.unsplash.com/photo-1460194436988-671f763436b7?w=300&h=420&fit=crop&auto=format',
    bannerImage:
      'https://images.unsplash.com/photo-1460194436988-671f763436b7?w=1400&h=360&fit=crop&auto=format',
    versions: ['0.218.15', '0.217.46', '0.216.9'],
    genre: 'Survival',
    officialDefinitionCount: 2,
    communityDefinitionCount: 9,
  },
  {
    id: 'ark',
    name: 'ARK: Survival Evolved',
    description:
      'Tame dinosaurs, build bases, and survive on a primordial island. Host your own ARK server for up to 70 players.',
    tags: ['Survival', 'Dinosaurs', 'Open World', 'PvP'],
    coverImage:
      'https://images.unsplash.com/photo-1700517937749-c26569febf87?w=300&h=420&fit=crop&auto=format',
    bannerImage:
      'https://images.unsplash.com/photo-1700517937749-c26569febf87?w=1400&h=360&fit=crop&auto=format',
    versions: ['358.23', '356.19', '354.14'],
    genre: 'Survival',
    officialDefinitionCount: 3,
    communityDefinitionCount: 16,
  },
  {
    id: 'rust',
    name: 'Rust',
    description:
      'The only aim in Rust is to survive. Gather resources, craft weapons, and outlast other players in this brutal open world.',
    tags: ['PvP', 'Survival', 'Crafting', 'Open World'],
    coverImage:
      'https://images.unsplash.com/photo-1776021810475-66aedccdcea9?w=300&h=420&fit=crop&auto=format',
    bannerImage:
      'https://images.unsplash.com/photo-1776021810475-66aedccdcea9?w=1400&h=360&fit=crop&auto=format',
    versions: ['2023.10', '2023.9', '2023.8'],
    genre: 'PvP Survival',
    officialDefinitionCount: 3,
    communityDefinitionCount: 21,
  },
  {
    id: 'project-zomboid',
    name: 'Project Zomboid',
    description:
      'An open-world isometric zombie survival horror game. Scavenge, craft, and outlast the undead horde with friends.',
    tags: ['Zombies', 'Survival', 'Isometric', 'Co-op'],
    coverImage:
      'https://images.unsplash.com/photo-1493515322954-4fa727e97985?w=300&h=420&fit=crop&auto=format',
    bannerImage:
      'https://images.unsplash.com/photo-1493515322954-4fa727e97985?w=1400&h=360&fit=crop&auto=format',
    versions: ['41.78.16', '41.77.21', '41.73.8'],
    genre: 'Zombie Survival',
    officialDefinitionCount: 2,
    communityDefinitionCount: 12,
  },
  {
    id: 'satisfactory',
    name: 'Satisfactory',
    description:
      'Explore and exploit an alien planet while building massive automated factories. Co-op factory building at its finest.',
    tags: ['Factory', 'Co-op', 'Exploration', 'Automation'],
    coverImage:
      'https://images.unsplash.com/photo-1647427060118-4911c9821b82?w=300&h=420&fit=crop&auto=format',
    bannerImage:
      'https://images.unsplash.com/photo-1647427060118-4911c9821b82?w=1400&h=360&fit=crop&auto=format',
    versions: ['1.0.0.4', '0.8.3.3', '0.8.2.0'],
    genre: 'Factory Building',
    officialDefinitionCount: 1,
    communityDefinitionCount: 7,
  },
  {
    id: 'v-rising',
    name: 'V Rising',
    description:
      'Awaken as a weakened vampire and rise to become the apex predator. Build your castle and dominate Vardoran.',
    tags: ['Vampire', 'Survival', 'Gothic', 'PvP'],
    coverImage:
      'https://images.unsplash.com/photo-1514539079130-25950c84af65?w=300&h=420&fit=crop&auto=format',
    bannerImage:
      'https://images.unsplash.com/photo-1514539079130-25950c84af65?w=1400&h=360&fit=crop&auto=format',
    versions: ['1.0.5', '1.0.4', '0.9.1'],
    genre: 'Survival RPG',
    officialDefinitionCount: 2,
    communityDefinitionCount: 11,
  },
  {
    id: '7-days',
    name: '7 Days to Die',
    description:
      'Post-apocalyptic survival horror combining FPS, tower defense, and RPG. Survive 7-day blood moon hordes.',
    tags: ['Zombies', 'Tower Defense', 'Survival', 'Horror'],
    coverImage:
      'https://images.unsplash.com/photo-1630695230041-8909e3204778?w=300&h=420&fit=crop&auto=format',
    bannerImage:
      'https://images.unsplash.com/photo-1630695230041-8909e3204778?w=1400&h=360&fit=crop&auto=format',
    versions: ['A21.2', 'A21.1', 'A20.7'],
    genre: 'Zombie Survival',
    officialDefinitionCount: 2,
    communityDefinitionCount: 10,
  },
  {
    id: 'dayz',
    name: 'DayZ',
    description:
      'Survive in post-Soviet Chernarus — find food, gear, and outlast both the infected and desperate survivors.',
    tags: ['Survival', 'Open World', 'PvP', 'Hardcore'],
    coverImage:
      'https://images.unsplash.com/photo-1569402928543-87a35efc0606?w=300&h=420&fit=crop&auto=format',
    bannerImage:
      'https://images.unsplash.com/photo-1569402928543-87a35efc0606?w=1400&h=360&fit=crop&auto=format',
    versions: ['1.24', '1.23', '1.22'],
    genre: 'Survival',
    officialDefinitionCount: 3,
    communityDefinitionCount: 14,
  },
  {
    id: 'space-engineers',
    name: 'Space Engineers',
    description:
      'Engineering, construction, and maintenance of space works in a realistic physics-based universe. Build starships.',
    tags: ['Sci-Fi', 'Engineering', 'Space', 'Sandbox'],
    coverImage:
      'https://images.unsplash.com/photo-1688407832489-cc9db90773f5?w=300&h=420&fit=crop&auto=format',
    bannerImage:
      'https://images.unsplash.com/photo-1688407832489-cc9db90773f5?w=1400&h=360&fit=crop&auto=format',
    versions: ['1.204.023', '1.203.040', '1.202.066'],
    genre: 'Sandbox',
    officialDefinitionCount: 2,
    communityDefinitionCount: 8,
  },
  {
    id: 'cs2',
    name: 'Counter-Strike 2',
    description:
      'The legendary tactical shooter, reinvented. Host your own dedicated CS2 server for competitive and casual play.',
    tags: ['FPS', 'Competitive', 'Tactical', 'Multiplayer'],
    coverImage:
      'https://images.unsplash.com/photo-1544411047-c491e34a24e0?w=300&h=420&fit=crop&auto=format',
    bannerImage:
      'https://images.unsplash.com/photo-1544411047-c491e34a24e0?w=1400&h=360&fit=crop&auto=format',
    versions: ['1.39.7.0', '1.38.9.0', '1.37.6.0'],
    genre: 'FPS',
    officialDefinitionCount: 2,
    communityDefinitionCount: 13,
  },
  {
    id: 'terraria',
    name: 'Terraria',
    description:
      'Dig, fight, explore, build. Over 400 unique enemies, 20 biomes, and endless depth across a 2D sandbox world.',
    tags: ['2D', 'Sandbox', 'Adventure', 'Co-op'],
    coverImage:
      'https://images.unsplash.com/photo-1651421569877-9f714e7822ba?w=300&h=420&fit=crop&auto=format',
    bannerImage:
      'https://images.unsplash.com/photo-1651421569877-9f714e7822ba?w=1400&h=360&fit=crop&auto=format',
    versions: ['1.4.4.9', '1.4.4.4', '1.4.3.6'],
    genre: 'Action Sandbox',
    officialDefinitionCount: 2,
    communityDefinitionCount: 15,
  },
]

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
