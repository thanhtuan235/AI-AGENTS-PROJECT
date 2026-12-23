import { NgModule } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { MatIconModule } from '@angular/material/icon';
import { MatTooltipModule } from '@angular/material/tooltip';
import { SidebarComponent } from './sidebar/sidebar.component';

/** Khung dùng chung cho trang chat và các trang quản trị. */
@NgModule({
  declarations: [SidebarComponent],
  imports: [CommonModule, RouterModule, MatIconModule, MatTooltipModule],
  exports: [SidebarComponent],
})
export class LayoutModule {}
