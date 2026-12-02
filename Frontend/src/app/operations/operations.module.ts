import { CommonModule } from '@angular/common';
import { NgModule } from '@angular/core';
import { ReactiveFormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { roleGuard } from '../core/auth';
import { AssignmentsComponent } from './assignments.component';
import { CashComponent } from './cash.component';
import { ClientsComponent } from './clients.component';

@NgModule({
  declarations: [AssignmentsComponent, CashComponent, ClientsComponent],
  imports: [
    CommonModule,
    ReactiveFormsModule,
    RouterModule.forChild([
      { path: 'assignments', component: AssignmentsComponent, canActivate: [roleGuard], data: { roles: ['GESTOR', 'ADMIN'] } },
      { path: 'cash', component: CashComponent, canActivate: [roleGuard], data: { roles: ['CAJERO'] } },
      { path: 'clients', component: ClientsComponent, canActivate: [roleGuard], data: { roles: ['CAJERO'] } },
    ]),
  ],
})
export class OperationsModule {}
