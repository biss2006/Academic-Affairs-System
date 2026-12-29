export interface BackupArtifact {
  id: string;
  fileName: string;
  provider: string;
  createdAt: string;
  sizeBytes: number;
  sha256: string;
  note?: string;
  lastDrillAt?: string;
  lastDrillSucceeded?: boolean;
  lastDrillDetail?: string;
  lastDrillDurationMilliseconds?: number;
}

export interface JobBacklog {
  pending: number;
  publishing: number;
  published: number;
  processing: number;
  expiredLeases: number;
  deferredPending?: number;
  nextRetryAt?: string;
  oldestUnfinishedAgeSeconds?: number;
}
