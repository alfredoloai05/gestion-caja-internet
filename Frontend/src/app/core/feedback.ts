import { Injectable, signal } from '@angular/core';

@Injectable({ providedIn: 'root' })
export class Feedback {
  readonly message = signal<string | null>(null);
  readonly pending = signal(0);
  ok(text: string): void { this.message.set(text); }
  clear(): void { this.message.set(null); }
}
