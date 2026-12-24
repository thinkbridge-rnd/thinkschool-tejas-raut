import { Component, inject } from '@angular/core';
import { Router, RouterLink, RouterOutlet } from '@angular/router';
import { AuthService } from './auth.service';

@Component({
  selector: 'app-root',
  imports: [RouterLink, RouterOutlet],
  templateUrl: './app.html',
  styleUrl: './app.css',
})
export class App {
  private readonly router = inject(Router);
  protected readonly authService = inject(AuthService);

  // Guards run only during navigation, so logging out must also leave a protected page.
  protected logout(): void {
    this.authService.logout();
    this.router.navigateByUrl('/quotes');
  }
}
