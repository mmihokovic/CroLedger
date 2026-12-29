import { Component } from '@angular/core';
import { bootstrapApplication } from '@angular/platform-browser';
import { RegisterPreview } from './app/register-prototype/preview';

// A separate browser-only build for evaluating the prototype without a database or session.
@Component({
  selector: 'app-root',
  imports: [RegisterPreview],
  template: '<app-register-preview />',
})
class StandalonePreview {}

bootstrapApplication(StandalonePreview).catch(console.error);
