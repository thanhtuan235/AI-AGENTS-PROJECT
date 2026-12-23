import { Component, EventEmitter, Input, Output } from '@angular/core';
import { Router } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';
import { ADMIN_MENU_ROLES, AuthUser } from '../../core/models/auth.models';
import { ChatSession } from '../../modules/chat/chat.models';

const ROLE_LABELS: { [role: string]: string } = {
  Employee: 'Nhân viên',
  Manager: 'Trưởng phòng',
  Admin: 'Quản trị viên',
};

@Component({
  selector: 'app-sidebar',
  templateUrl: './sidebar.component.html',
  styleUrls: ['./sidebar.component.scss'],
})
export class SidebarComponent {
  @Input() sessions: ChatSession[] = [];
  @Input() currentSessionId: number | null = null;
  @Input() loading = false;
  @Input() failed = false;
  /** Khóa chuyển phiên khi trợ lý đang trả lời. */
  @Input() busy = false;
  @Output() newChat = new EventEmitter<void>();
  @Output() openSession = new EventEmitter<ChatSession>();

  readonly menu = [
    { path: '/admin/knowledge-base', icon: 'menu_book', label: 'Kho tri thức' },
    { path: '/admin/reports', icon: 'assessment', label: 'Dashboard & Báo cáo' },
    { path: '/admin/ai-config', icon: 'tune', label: 'Cấu hình AI & Logs' },
  ];
  readonly user: AuthUser | null;
  readonly showMenu: boolean;

  constructor(private readonly authService: AuthService, private readonly router: Router) {
    this.user = this.authService.getUser();
    this.showMenu = !!this.user && ADMIN_MENU_ROLES.indexOf(this.user.role) !== -1;
  }

  get roleLabel(): string {
    return this.user ? ROLE_LABELS[this.user.role] || this.user.role : '';
  }

  /** Chữ cái đầu của hai từ cuối: "Trần Văn Hùng" -> "VH". */
  get initials(): string {
    const words = ((this.user && this.user.name) || '').trim().split(/\s+/);
    return words.slice(-2).map((word) => word.charAt(0)).join('').toUpperCase();
  }

  logout(): void {
    this.authService.logout();
    this.router.navigate(['/login']);
  }
}
