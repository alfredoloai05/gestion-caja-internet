import { Component, input, output } from '@angular/core';

@Component({
  selector: 'app-screen-error',
  template: `
    @if (message(); as text) {
      <div class="screen-error">
        <p class="field-error" role="alert">{{text}}</p>
        @if (retryable()) {
          <button type="button" class="secondary" [disabled]="busy()" (click)="retry.emit()">Reintentar</button>
        }
      </div>
    }
  `
})
export class ScreenErrorComponent {
  readonly message = input.required<string | null>();
  readonly retryable = input(false);
  readonly busy = input(false);
  readonly retry = output<void>();
}
