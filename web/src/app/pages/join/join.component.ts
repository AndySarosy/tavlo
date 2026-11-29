import { Component, OnInit, PendingTasks, inject, input, signal } from '@angular/core';
import { Router } from '@angular/router';
import { RoomConnectionService } from '../../core/room-connection.service';
import { hubMessage } from '../../core/hub-message';
import { seatStorage } from '../../core/seat-storage';

export const MAX_NAME = 20;

/** Validates a display name; returns an error message or null. */
export function nameError(name: string): string | null {
  const trimmed = name.trim();
  if (!trimmed) return 'Enter a name';
  if (trimmed.length > MAX_NAME) return `Name must be ${MAX_NAME} characters or fewer`;
  return null;
}

/** /r/:code — the QR target. One field, one button. Rejoins automatically when this browser already has a seat. */
@Component({
  selector: 'app-join',
  template: `
    <main class="page narrow">
      <p class="eyebrow">Joining room</p>
      <h1 class="room-code">{{ roomCode() }}</h1>

      @if (rejoining()) {
        <p class="muted">Taking you back to your seat…</p>
      } @else {
        <form (submit)="join($event)" novalidate>
          <label for="name">Your name</label>
          <input id="name" name="name" autocomplete="nickname" [attr.maxlength]="maxName"
                 [value]="name()" (input)="name.set($any($event.target).value)" autofocus />
          @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
          <button type="submit" class="primary" [disabled]="busy()">Join</button>
        </form>
      }
    </main>
  `,
})
export class JoinComponent implements OnInit {
  /** Route parameter (component input binding). */
  readonly code = input.required<string>();

  private readonly rooms = inject(RoomConnectionService);
  private readonly router = inject(Router);
  private readonly tasks = inject(PendingTasks);

  protected readonly maxName = MAX_NAME;
  protected readonly name = signal('');
  protected readonly error = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly rejoining = signal(false);
  protected readonly roomCode = () => this.code().trim().toUpperCase();

  ngOnInit(): void {
    const code = this.roomCode();
    if (!seatStorage.load(code)) return;
    this.rejoining.set(true);
    void this.tasks.run(async () => {
      try {
        if (await this.rooms.rejoin(code)) await this.router.navigate(['/room', code]);
      } catch {
        // The seat is gone (kicked, or the room restarted). Fall back to the name form.
      } finally {
        this.rejoining.set(false);
      }
    });
  }

  protected join(event: Event): void {
    event.preventDefault();
    const problem = nameError(this.name());
    this.error.set(problem);
    if (problem || this.busy()) return;

    const code = this.roomCode();
    this.busy.set(true);
    void this.tasks.run(async () => {
      try {
        await this.rooms.joinRoom(code, this.name().trim());
        await this.router.navigate(['/room', code]);
      } catch (e) {
        this.error.set(hubMessage(e));
      } finally {
        this.busy.set(false);
      }
    });
  }
}
