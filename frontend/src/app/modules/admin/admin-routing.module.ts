import { NgModule } from '@angular/core';
import { Routes, RouterModule } from '@angular/router';
import { DashboardComponent } from './components/dashboard/dashboard.component';
import { AdminShellComponent } from '../../layout/admin-shell/admin-shell.component';
import { AiConfigComponent } from './components/ai-config/ai-config.component';
import { ReportsComponent } from './components/reports/reports.component';
import { KnowledgeBaseComponent } from './components/knowledge-base/knowledge-base.component';

const routes: Routes = [
  // Bản mock cổng eOffice cũ, không dùng sidebar chung
  { path: 'dashboard', component: DashboardComponent },
  {
    path: '',
    component: AdminShellComponent,
    children: [
      { path: '', redirectTo: 'knowledge-base', pathMatch: 'full' },
      { path: 'knowledge-base', component: KnowledgeBaseComponent },
      { path: 'reports', component: ReportsComponent },
      { path: 'ai-config', component: AiConfigComponent },
    ],
  },
];

@NgModule({
  imports: [RouterModule.forChild(routes)],
  exports: [RouterModule],
})
export class AdminRoutingModule {}
