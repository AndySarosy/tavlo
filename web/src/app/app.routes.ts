import { Routes } from '@angular/router';
import { HomeComponent } from './pages/home/home.component';
import { JoinComponent } from './pages/join/join.component';
import { LobbyComponent } from './pages/lobby/lobby.component';

export const routes: Routes = [
  { path: '', component: HomeComponent, title: 'Tavlo' },
  { path: 'r/:code', component: JoinComponent, title: 'Join · Tavlo' },
  { path: 'room/:code', component: LobbyComponent, title: 'Room · Tavlo' },
  { path: '**', redirectTo: '' },
];
