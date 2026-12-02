import { Component, inject, signal } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Auth, roles } from './core/auth';
import { Feedback } from './core/feedback';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './shell.component.html'
})
export class ShellComponent {
  readonly auth = inject(Auth);
  readonly feedback = inject(Feedback);
  readonly menuOpen = signal(false);
  readonly roles = roles;
}
