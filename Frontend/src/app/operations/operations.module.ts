import { CommonModule } from '@angular/common';
import { NgModule } from '@angular/core';
import { ReactiveFormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { permissionGuard } from '../core/permission.guard';
import { ScreenErrorComponent } from '../core/screen-error.component';
import { AssignmentsComponent } from './assignments.component';
import { CashComponent } from './cash.component';
import { ClientsComponent } from './clients.component';

@NgModule({
  declarations: [AssignmentsComponent, CashComponent, ClientsComponent],
  imports: [
    CommonModule,
    ReactiveFormsModule,
    ScreenErrorComponent,
    RouterModule.forChild([
      { path: 'assignments', component: AssignmentsComponent, canActivate: [permissionGuard], data: { permission: '/assignments' } },
      { path: 'cash', component: CashComponent, canActivate: [permissionGuard], data: { permission: '/cash' } },
      { path: 'clients', component: ClientsComponent, canActivate: [permissionGuard], data: { permission: '/clients' } },
    ]),
  ],
})
export class OperationsModule {}
