import { Component, DestroyRef, NgZone, effect, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { PRIMARY_OUTLET, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { finalize, fromEvent, merge, timer } from 'rxjs';
import { apiMessage } from './core/api-message';
import { Auth, roles } from './core/auth';
import { Feedback } from './core/feedback';
import { ScreenErrorComponent } from './core/screen-error.component';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, ScreenErrorComponent],
  templateUrl: './shell.component.html'
})
export class ShellComponent {
  readonly auth = inject(Auth);
  readonly feedback = inject(Feedback);
  readonly roles = roles;
  readonly menuOpen = signal(false);
  readonly loggingOut = signal(false);
  readonly logoutError = signal<string | null>(null);
  private readonly router = inject(Router);

  constructor() {
    const zone = inject(NgZone);
    const destroyRef = inject(DestroyRef);
    zone.runOutsideAngular(() => {
      merge(timer(15_000, 15_000), fromEvent(window, 'focus')).pipe(takeUntilDestroyed(destroyRef)).subscribe(() => {
        if (this.auth.user() && document.visibilityState !== 'hidden') {
          // Run the request outside the zone and re-enter only when updating the route through the effect.
          void this.auth.refresh();
        }
      });
    });
    effect(() => {
      if (!this.auth.user() || this.router.currentNavigation() || !this.router.navigated) return;
      let route = this.router.routerState.snapshot.root.firstChild;
      while (route) {
        const permission: unknown = route.data['permission'];
        if (typeof permission === 'string' && !this.auth.permits(permission)) {
          void zone.run(() => this.router.navigateByUrl(this.auth.landing()));
          return;
        }
        route = route.children.find(child => child.outlet === PRIMARY_OUTLET) ?? null;
      }
    });
  }

  signOut(): void {
    if (this.loggingOut()) return;
    this.logoutError.set(null);
    this.loggingOut.set(true);
    this.auth.logout().pipe(finalize(() => this.loggingOut.set(false))).subscribe({
      error: error => this.logoutError.set(apiMessage(error, 'No se pudo cerrar la sesión.'))
    });
  }
}
