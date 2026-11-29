import { Component, PendingTasks, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { RoomConnectionService } from '../../core/room-connection.service';
import { hubMessage } from '../../core/hub-message';
import { MAX_NAME, nameError } from '../join/join.component';

/** "/" — host a new room, or type a room code to join one. */
@Component({
  selector: 'app-home',
  template: `
    <main class="page narrow">
      <h1 class="brand">Tavlo</h1>
      <p class="muted">Card games with friends in the same room. Nothing to install.</p>

      <section class="panel">
        <h2>Host a game</h2>
        <form (submit)="host($event)" novalidate>
          <label for="host-name">Your name</label>
          <input id="host-name" autocomplete="nickname" [attr.maxlength]="maxName"
                 [value]="hostName()" (input)="hostName.set($any($event.target).value)" />
          @if (hostError()) { <p class="error" role="alert">{{ hostError() }}</p> }
          <button type="submit" class="primary" [disabled]="busy()">Host a game</button>
        </form>
      </section>

      <section class="panel">
        <h2>Join a game</h2>
        <form (submit)="joinByCode($event)" novalidate>
          <label for="code">Room code</label>
          <input id="code" class="code-input" autocomplete="off" autocapitalize="characters" maxlength="4"
                 [value]="code()" (input)="onCode($any($event.target))" />
          @if (codeError()) { <p class="error" role="alert">{{ codeError() }}</p> }
          <button type="submit">Join a game</button>
        </form>
      </section>
    </main>
  `,
})
export class HomeComponent {
  private readonly rooms = inject(RoomConnectionService);
  private readonly router = inject(Router);
  private readonly tasks = inject(PendingTasks);

  protected readonly maxName = MAX_NAME;
  protected readonly hostName = signal('');
  protected readonly hostError = signal<string | null>(null);
  protected readonly code = signal('');
  protected readonly codeError = signal<string | null>(null);
  protected readonly busy = signal(false);

  protected onCode(el: HTMLInputElement): void {
    const upper = el.value.toUpperCase().replace(/[^A-Z]/g, '');
    el.value = upper;
    this.code.set(upper);
  }

  protected host(event: Event): void {
    event.preventDefault();
    const problem = nameError(this.hostName());
    this.hostError.set(problem);
    if (problem || this.busy()) return;
    this.busy.set(true);
    void this.tasks.run(async () => {
      try {
        const seat = await this.rooms.createRoom(this.hostName());
        await this.router.navigate(['/room', seat.roomCode]);
      } catch (e) {
        this.hostError.set(hubMessage(e));
      } finally {
        this.busy.set(false);
      }
    });
  }

  protected joinByCode(event: Event): void {
    event.preventDefault();
    const code = this.code();
    if (code.length !== 4) {
      this.codeError.set('Room codes are 4 letters');
      return;
    }
    this.codeError.set(null);
    void this.router.navigate(['/r', code]);
  }
}
