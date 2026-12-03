import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Contract, InternetService, PaymentMethod } from './operations.models';

interface NewContract {
  turnId: number;
  clientId: number;
  serviceId: number;
  paymentMethodId: number;
  endDate: string;
}

interface Receipt {
  id: number;
  contractId: number;
  amount: number;
  paidAt: string;
  turnId: number;
}

@Injectable({ providedIn: 'root' })
export class CashApi {
  private readonly http = inject(HttpClient);

  services() { return this.http.get<InternetService[]>('/api/services'); }
  paymentMethods() { return this.http.get<PaymentMethod[]>('/api/payment-methods'); }

  contracts(clientId: number) {
    return this.http.get<Contract[]>('/api/contracts', { params: { clientId } });
  }

  createContract(input: NewContract) { return this.http.post<Contract>('/api/contracts', input); }

  pay(id: number, turnId: number, amount: number) {
    return this.http.post<Receipt>('/api/contracts/' + id + '/payments', { turnId, amount });
  }

  replace(id: number, turnId: number, serviceId: number) {
    return this.http.post<Contract>('/api/contracts/' + id + '/replace', { turnId, serviceId });
  }

  changePaymentMethod(id: number, turnId: number, paymentMethodId: number) {
    return this.http.put<Contract>('/api/contracts/' + id + '/payment-method', { turnId, paymentMethodId });
  }

  cancelContract(id: number, turnId: number) {
    return this.http.delete<Contract>('/api/contracts/' + id, { params: { turnId } });
  }
}
