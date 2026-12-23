import { Component, OnInit } from '@angular/core';
import { Router } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';
import { ChatSession } from '../../modules/chat/chat.models';
import { NEW_CHAT, SessionApiService, sessionStorageKey } from '../../modules/chat/services/session-api.service';

/** Khung trang quản trị: cùng sidebar với trang chat; chọn phiên thì quay lại /chat. */
@Component({
  selector: 'app-admin-shell',
  template: `
    <app-sidebar [sessions]="sessions" [loading]="loading" [failed]="failed"
                 (newChat)="goToChat(null)" (openSession)="goToChat($event)"></app-sidebar>
    <main><router-outlet></router-outlet></main>
  `,
  styles: [`
    :host { display: flex; height: 100vh; background: var(--color-background); }
    main { min-width: 0; flex: 1; overflow-y: auto; }
  `],
})
export class AdminShellComponent implements OnInit {
  sessions: ChatSession[] = [];
  loading = true;
  failed = false;

  constructor(
    private readonly sessionApi: SessionApiService,
    private readonly authService: AuthService,
    private readonly router: Router
  ) {}

  ngOnInit(): void {
    this.sessionApi.list().subscribe(
      (sessions) => {
        this.sessions = sessions;
        this.loading = false;
      },
      () => {
        this.loading = false;
        this.failed = true;
      }
    );
  }

  goToChat(session: ChatSession | null): void {
    localStorage.setItem(
      sessionStorageKey(this.authService.getUser()),
      session ? String(session.session_id) : NEW_CHAT
    );
    this.router.navigate(['/chat']);
  }
}
