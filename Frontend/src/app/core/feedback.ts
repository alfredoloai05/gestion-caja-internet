import { Injectable, signal } from '@angular/core';

@Injectable({ providedIn: 'root' })
export class Feedback {
  readonly message = signal<{ text: string; kind: 'ok' | 'error' } | null>(null);
  readonly pending = signal(0);
  ok(text: string): void { this.message.set({ text, kind: 'ok' }); }
  error(text: string): void { this.message.set({ text, kind: 'error' }); }
  clear(): void { this.message.set(null); }
}
