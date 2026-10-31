export const applicationRoles = [
  'Administrador',
  'Director',
  'Secretaria',
  'Maestro'
] as const;

export type ApplicationRole =
  typeof applicationRoles[number];

export interface RegisterUserRequest {
  readonly nombres: string;
  readonly apellidos: string;
  readonly userName: string;
  readonly phoneNumber: string;
  readonly email: string;
  readonly password: string;
  readonly passwordConfirmation: string;
  readonly role: ApplicationRole;
  readonly document: File;
}

export interface RegisterUserResponse {
  readonly userId: string;
}