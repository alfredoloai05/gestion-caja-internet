import { Component, NgModule, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterModule } from '@angular/router';
import { finalize, Observable } from 'rxjs';
import { Auth, passwordPattern, usernamePattern } from '../core/auth';
import { Feedback } from '../core/feedback';
import { AuthApi } from '../core/auth.api';
import { apiMessage } from '../core/api-message';
import { ScreenErrorComponent } from '../core/screen-error.component';

@Component({ standalone: false, templateUrl: './access.component.html' })
export class AccessComponent {
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private auth = inject(Auth);
  private api = inject(AuthApi);
  readonly error = signal<string | null>(null);
  private feedback = inject(Feedback);
  readonly mode: string = this.route.snapshot.parent?.data['mode'] || 'login';
  readonly username = new FormControl('', { nonNullable: true, validators: this.mode === 'login'
    ? [Validators.required, Validators.pattern(usernamePattern)] : [Validators.required] });
  readonly password = new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.pattern(passwordPattern)] });
  readonly busy = signal(false);
  readonly sent = signal(false);
  readonly token = this.route.snapshot.queryParamMap.get('token') || '';

  submit(): void {
    if (this.busy()) return;
    this.feedback.clear();
    this.error.set(null);
    this.username.markAsTouched();
    this.password.markAsTouched();
    if (this.mode !== 'reset' && this.username.invalid) return;
    if (this.mode !== 'forgot' && this.password.invalid) return;
    if (this.mode === 'reset' && !this.token) return;
    const name = this.username.value.trim();
    if (this.mode !== 'reset' && !name) { this.username.setErrors({ required: true }); return; }
    const operation: Observable<unknown> = this.mode === 'login' ? this.auth.login(name, this.password.value)
      : this.mode === 'forgot' ? this.api.recover(name)
      : this.api.reset(this.token, this.password.value);
    this.busy.set(true);
    operation.pipe(finalize(() => this.busy.set(false))).subscribe({
      next: () => {
        this.password.reset();
        if (this.mode === 'login') void this.router.navigateByUrl(this.auth.landing());
        else if (this.mode === 'forgot') this.sent.set(true);
        else {
          this.feedback.ok('Contraseña actualizada. Puedes ingresar con tu nueva contraseña.');
          void this.router.navigateByUrl('/login');
        }
      },
      error: error => this.error.set(apiMessage(error, this.mode === 'login' ? 'No se pudo iniciar la sesión.' :
        this.mode === 'forgot' ? 'No se pudo solicitar la recuperación.' : 'No se pudo actualizar la contraseña.'))
    });
  }
}

@NgModule({
  declarations: [AccessComponent],
  imports: [ReactiveFormsModule, ScreenErrorComponent, RouterModule.forChild([{ path: '', component: AccessComponent }])]
})
export class AccessModule {}
