import { NgModule } from '@angular/core';
import { CommonModule } from '@angular/common';

import { AdminRoutingModule } from './admin-routing.module';
import { DashboardComponent } from './components/dashboard/dashboard.component';
import { AdminShellComponent } from '../../layout/admin-shell/admin-shell.component';
import { LayoutModule } from '../../layout/layout.module';
import { SessionApiService } from '../chat/services/session-api.service';
import { AiConfigComponent } from './components/ai-config/ai-config.component';
import { ReportsComponent } from './components/reports/reports.component';
import { KnowledgeBaseComponent } from './components/knowledge-base/knowledge-base.component';
import { SharedMaterialModule } from '../../shared/shared-material.module';

@NgModule({
  declarations: [
    DashboardComponent,
    KnowledgeBaseComponent,
    ReportsComponent,
    AiConfigComponent,
    AdminShellComponent,
  ],
  imports: [CommonModule, AdminRoutingModule, SharedMaterialModule, LayoutModule],
  providers: [SessionApiService],
})
export class AdminModule {}
