import { configureAuth } from './app/core/config/auth.config';
import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { App } from './app/app';

configureAuth();

bootstrapApplication(App, appConfig).catch((err) => console.error(err));
