export interface CurrentSessionResponse {
  readonly authenticated: boolean;
  readonly userId: string;
  readonly userName: string;
  readonly roles: readonly string[];
  readonly authenticationMethods:
    readonly string[];
  readonly correlationId: string;
}