// Mirrors of the server's hub DTOs (src/Tavlo.Server/Hubs/HubContracts.cs). JSON is camelCase.

export interface JoinResult {
  roomCode: string;
  seat: number;
  displayName: string;
  seatToken: string;
  isHost: boolean;
}

export interface LobbySeat {
  seat: number;
  name: string;
  isHost: boolean;
  connected: boolean;
}

export interface LobbyView {
  roomCode: string;
  seats: LobbySeat[];
  gameStarted: boolean;
  gameType: string | null;
}

/** A client intent; the server picks the game action by `type`. */
export interface Intent {
  type: string;
  [key: string]: unknown;
}
