import { Component, NgModule, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterModule } from '@angular/router';
import { finalize } from 'rxjs';
import { Auth, passwordPattern, usernamePattern } from '../core/auth';
import { Feedback } from '../core/feedback';

@Component({ standalone: false, templateUrl: './access.component.html' })
export class AccessComponent {
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private auth = inject(Auth);
  private http = inject(HttpClient);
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
    this.username.markAsTouched();
    this.password.markAsTouched();
    if (this.mode !== 'reset' && this.username.invalid) return;
    if (this.mode !== 'forgot' && this.password.invalid) return;
    if (this.mode === 'reset' && !this.token) return;
    const name = this.username.value.trim();
    if (this.mode !== 'reset' && !name) { this.username.setErrors({ required: true }); return; }
    const operation = this.mode === 'login' ? this.auth.login(name, this.password.value)
      : this.mode === 'forgot' ? this.http.post('/api/auth/forgot-password', { username: name })
      : this.http.post('/api/auth/reset-password', { token: this.token, password: this.password.value });
    this.busy.set(true);
    operation.pipe(finalize(() => this.busy.set(false))).subscribe({
      next: () => {
        this.password.reset();
        if (this.mode === 'login') void this.router.navigateByUrl('/welcome');
        else if (this.mode === 'forgot') this.sent.set(true);
        else {
          this.feedback.ok('Contraseña actualizada. Puedes ingresar con tu nueva contraseña.');
          void this.router.navigateByUrl('/login');
        }
      },
      error: () => {}
    });
  }
}

@NgModule({
  declarations: [AccessComponent],
  imports: [ReactiveFormsModule, RouterModule.forChild([{ path: '', component: AccessComponent }])]
})
export class AccessModule {}
