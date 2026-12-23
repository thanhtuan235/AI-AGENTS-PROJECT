import { Injectable } from '@angular/core';
import { ActivatedRouteSnapshot, CanActivate, Router, UrlTree } from '@angular/router';
import { AuthService } from '../services/auth.service';

@Injectable()
export class RoleGuard implements CanActivate {
  constructor(
    private readonly authService: AuthService,
    private readonly router: Router
  ) {}

  canActivate(route: ActivatedRouteSnapshot): boolean | UrlTree {
    const roles: string[] = route.data.roles || [];
    const user = this.authService.getUser();
    return !!user && roles.indexOf(user.role) !== -1
      ? true
      : this.router.createUrlTree(['/chat']);
  }
}
