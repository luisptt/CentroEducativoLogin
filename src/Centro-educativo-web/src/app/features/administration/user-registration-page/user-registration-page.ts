import {
  Component,
  computed,
  inject,
  OnInit,
  signal
} from '@angular/core';

import {
  AbstractControl,
  FormControl,
  FormGroup,
  ReactiveFormsModule,
  ValidationErrors,
  Validators
} from '@angular/forms';

import {
  Router
} from '@angular/router';

import {
  finalize
} from 'rxjs';

import {
  AuthSessionService
} from '../../../core/auth/auth-session.service';

import {
  ApiError,
  mapApiError
} from '../../../core/http/api-error';

import {
  SessionApiService
} from '../../../core/session/session-api.service';

import {
  CurrentSessionResponse
} from '../../../core/session/session.models';

import {
  ApplicationRole,
  applicationRoles,
  RegisterUserResponse
} from '../../../core/users/user-registration.models';

import {
  UsersApiService
} from '../../../core/users/users-api.service';

import {
  SessionLogoutService
} from '../../../core/auth/session-logout.service';

@Component({
  selector: 'app-user-registration-page',
  imports: [ReactiveFormsModule],
  templateUrl:
    './user-registration-page.html',
  styleUrl:
    './user-registration-page.scss'
})
export class UserRegistrationPage
  implements OnInit {
  private static readonly maximumFileSize =
    10 * 1024 * 1024;

  private readonly sessionApi =
    inject(SessionApiService);

  private readonly usersApi =
    inject(UsersApiService);

  private readonly authSession =
    inject(AuthSessionService);

  private readonly router =
    inject(Router);

  private readonly sessionLogout =
    inject(SessionLogoutService);

  private documentInput:
    HTMLInputElement | null = null;

  readonly roles = applicationRoles;

  readonly currentSession =
    signal<CurrentSessionResponse | null>(
      null
    );

  readonly selectedDocument =
    signal<File | null>(null);

  readonly sessionLoading = signal(true);
  readonly submitting = signal(false);

  readonly error =
    signal<ApiError | null>(null);

  readonly documentError =
    signal<string | null>(null);

  readonly registrationResult =
    signal<RegisterUserResponse | null>(
      null
    );

  readonly isAdministrator = computed(
    () =>
      this.currentSession()
        ?.roles.includes(
          'Administrador'
        ) === true
  );

  readonly registrationForm = new FormGroup(
      {
        nombres: new FormControl('', {
          nonNullable: true,
          validators: [
            Validators.required,
            Validators.maxLength(100)
          ]
        }),

        apellidos: new FormControl('', {
          nonNullable: true,
          validators: [
            Validators.required,
            Validators.maxLength(100)
          ]
        }),

        userName: new FormControl('', {
          nonNullable: true,
          validators: [
            Validators.required,
            Validators.maxLength(256),
            Validators.pattern(
              /^[A-Za-z0-9._-]+$/
            )
          ]
        }),

        phoneNumber: new FormControl('', {
          nonNullable: true,
          validators: [
            Validators.required,
            Validators.maxLength(30),
            Validators.pattern(
              /^[0-9+() -]+$/
            )
          ]
        }),

        email: new FormControl('', {
          nonNullable: true,
          validators: [
            Validators.required,
            Validators.email,
            Validators.maxLength(254),
            Validators.pattern(
              /^[A-Za-z0-9](?:[A-Za-z0-9._%+-]*[A-Za-z0-9])?@[A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?)+$/
            )
          ]
        }),

        password: new FormControl('', {
          nonNullable: true,
          validators: [
            Validators.required,
            Validators.minLength(12),
            Validators.maxLength(128)
          ]
        }),

        passwordConfirmation:
          new FormControl('', {
            nonNullable: true,
            validators: [
              Validators.required,
              Validators.maxLength(128)
            ]
          }),

        role:
          new FormControl<ApplicationRole>(
            'Maestro',
            {
              nonNullable: true,
              validators: [
                Validators.required
              ]
            }
          )
      },
      {
        validators: [
          passwordsMatchValidator
        ]
      }
    );

  ngOnInit(): void {
    this.loadSession();
  }

  register(): void {
    this.error.set(null);
    this.registrationResult.set(null);

    if (this.registrationForm.invalid) {
      this.registrationForm
        .markAllAsTouched();

      return;
    }

    const document =
      this.selectedDocument();

    if (document === null) {
      this.documentError.set(
        'Selecciona un documento PDF o JPEG.'
      );

      return;
    }

    if (!this.isAdministrator()) {
      return;
    }

    const values =
      this.registrationForm.getRawValue();

    this.submitting.set(true);

    this.usersApi.register({
      nombres: values.nombres.trim(),
      apellidos: values.apellidos.trim(),
      userName: values.userName.trim(),
      phoneNumber: values.phoneNumber.trim(),
      email: values.email.trim(),
      password: values.password,
      passwordConfirmation:
        values.passwordConfirmation,
      role: values.role,
      document
    })
    .pipe(
      finalize(() =>
        this.submitting.set(false)
      )
    )
    .subscribe({
      next: response => {
        this.registrationResult.set(
          response
        );

        this.registrationForm.reset({
          nombres: '',
          apellidos: '',
          userName: '',
          phoneNumber: '',
          email: '',
          password: '',
          passwordConfirmation: '',
          role: 'Maestro'
        });

        this.selectedDocument.set(null);
        this.documentError.set(null);

        if (this.documentInput !== null) {
          this.documentInput.value = '';
        }
      },

      error: requestError => {
        const mappedError =
          mapApiError(requestError);

        this.error.set(mappedError);

        if (mappedError.status === 401) {
          this.authSession.clear();
          void this.router.navigateByUrl(
            '/login'
          );
        }
      }
    });
  }

  onDocumentSelected(
    event: Event
  ): void {
    const input =
      event.target as HTMLInputElement;

    this.documentInput = input;
    this.documentError.set(null);
    this.registrationResult.set(null);
    this.selectedDocument.set(null);

    const document =
      input.files?.item(0) ?? null;

    if (document === null) {
      return;
    }

    const normalizedName =
      document.name.toLowerCase();

    const hasAllowedExtension =
      normalizedName.endsWith('.pdf') ||
      normalizedName.endsWith('.jpg') ||
      normalizedName.endsWith('.jpeg');

    if (!hasAllowedExtension) {
      this.rejectDocument(
        'Solo se permiten documentos PDF o JPEG.'
      );

      return;
    }

    if (
      document.size <= 0 ||
      document.size >
        UserRegistrationPage
          .maximumFileSize
    ) {
      this.rejectDocument(
        'El documento debe contener datos y no superar 10 MB.'
      );

      return;
    }

    const normalizedType =
      document.type.toLowerCase();

    if (
      normalizedType.length > 0 &&
      normalizedType !==
        'application/pdf' &&
      normalizedType !==
        'image/jpeg'
    ) {
      this.rejectDocument(
        'El tipo declarado del documento no es válido.'
      );

      return;
    }

    this.selectedDocument.set(document);
  }

  logout(): void {
    this.sessionLogout.logout();
  }

  formatFileSize(
    size: number
  ): string {
    return `${(
      size / 1024 / 1024
    ).toFixed(2)} MB`;
  }

  irAlListadoUsuarios(): void {

    void this.router.navigateByUrl(
      '/administration/users/list'
    );
  }

  private loadSession(): void {
    this.sessionLoading.set(true);
    this.error.set(null);

    this.sessionApi
      .getCurrentSession()
      .pipe(
        finalize(() =>
          this.sessionLoading.set(false)
        )
      )
      .subscribe({
        next: response => {
          this.currentSession.set(
            response
          );
        },

        error: requestError => {
          const mappedError =
            mapApiError(requestError);

          this.error.set(mappedError);

          if (
            mappedError.status === 401
          ) {
            this.authSession.clear();

            void this.router.navigateByUrl(
              '/login'
            );
          }
        }
      });
  }

  private rejectDocument(
    message: string
  ): void {
    this.documentError.set(message);

    if (this.documentInput !== null) {
      this.documentInput.value = '';
    }
  }
}

function passwordsMatchValidator(
  control: AbstractControl
  ): ValidationErrors | null {
  const password =
    control.get('password')?.value;

  const confirmation =
    control.get(
      'passwordConfirmation'
    )?.value;

  if (password === confirmation) {
    return null;
  }

  return {
    passwordMismatch: true
  };

}
