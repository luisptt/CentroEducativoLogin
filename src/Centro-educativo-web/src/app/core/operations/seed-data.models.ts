export interface SeedDataRowsByYear {
  year: number;
  partition: number;
  rows: number;
}

export interface SeedDataRowsByState {
  state: string;
  rows: number;
}

export interface PersistedSeedDataCounts {
  persons: number;
  students: number;
  enrollments: number;
  attendances: number;
}

export interface SeedDataResponse {
  mode: 'Rollback' | 'Commit';
  syntheticStudents: number;
  syntheticEnrollments: number;
  attendanceRows: number;
  totalElapsedMilliseconds: number;
  bulkCopyElapsedMilliseconds: number;
  rowsByYear: SeedDataRowsByYear[];
  rowsByState: SeedDataRowsByState[];
  rolledBack: boolean;
  persistedAfterExecution: PersistedSeedDataCounts;
}
