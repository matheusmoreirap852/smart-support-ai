import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting, HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { APP_RUNTIME_CONFIG, AppRuntimeConfig } from './runtime-config';
import { PaymentsCheckout } from './payments-checkout';

describe('PaymentsCheckout', () => {
  let fixture: ComponentFixture<PaymentsCheckout>;
  let http: HttpTestingController;

  beforeEach(() => {
    const config: AppRuntimeConfig = {
      apiBaseUrl: '',
      paymentsApiBaseUrl: 'http://localhost:5090',
      tenantId: '',
      clientId: '',
      apiScope: '',
      jobsApiScope: '',
    };
    TestBed.configureTestingModule({
      imports: [PaymentsCheckout],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: APP_RUNTIME_CONFIG, useValue: config },
      ],
    });
    fixture = TestBed.createComponent(PaymentsCheckout);
    http = TestBed.inject(HttpTestingController);
    fixture.detectChanges();
  });

  afterEach(() => http.verify());

  it('creates checkout using only the offer ID and email with an idempotency key', async () => {
    const catalog = http.expectOne('http://localhost:5090/api/v1/catalog');
    catalog.flush([
      {
        id: 'consultation',
        name: 'Consultoria',
        description: 'Sessão inicial',
        unitAmount: 125,
        currency: 'BRL',
      },
    ]);
    await fixture.whenStable();
    fixture.detectChanges();

    const selectButton: HTMLButtonElement =
      fixture.nativeElement.querySelector('.payment-card button');
    selectButton.click();
    fixture.detectChanges();

    const email: HTMLInputElement = fixture.nativeElement.querySelector('input[name="customerEmail"]');
    email.value = 'cliente@example.com';
    email.dispatchEvent(new Event('input', { bubbles: true }));
    email.dispatchEvent(new Event('change', { bubbles: true }));
    fixture.debugElement
      .query(By.css('input[name="customerEmail"]'))
      .triggerEventHandler('ngModelChange', 'cliente@example.com');
    fixture.detectChanges();

    const checkoutButton: HTMLButtonElement =
      fixture.nativeElement.querySelector('.payment-form button[type="submit"]');
    expect(checkoutButton.disabled).toBeFalse();
    checkoutButton.click();

    const request = http.expectOne('http://localhost:5090/api/v1/checkouts');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({
      offerId: 'consultation',
      customerEmail: 'cliente@example.com',
    });
    expect(request.request.headers.get('Idempotency-Key')).toMatch(
      /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i,
    );
    request.flush({
      orderId: 'order-1',
      serviceName: 'Consultoria',
      amount: 125,
      currency: 'BRL',
      status: 'Pending',
      checkoutUrl: 'https://www.mercadopago.com/checkout/example',
    });
    await fixture.whenStable();
    fixture.detectChanges();

    const checkoutLink: HTMLAnchorElement = fixture.nativeElement.querySelector('.payment-result a');
    expect(checkoutLink.getAttribute('href')).toBe('https://www.mercadopago.com/checkout/example');
  });
});
