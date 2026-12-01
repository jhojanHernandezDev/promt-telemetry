import { Routes } from '@angular/router';
import { AgenticaComponent } from './agentica/agentica.component';
import { ProyectoComponent } from './paginas/proyecto.component';
import { ResumenComponent } from './paginas/resumen.component';

export const routes: Routes = [
  { path: '', component: ResumenComponent, title: 'Telemetría IA' },
  { path: 'proyectos/:id', component: ProyectoComponent, title: 'Proyecto · Telemetría IA' },
  { path: 'agentica', component: AgenticaComponent, title: 'Uso agéntico · Telemetría IA' },
  { path: '**', redirectTo: '' },
];
