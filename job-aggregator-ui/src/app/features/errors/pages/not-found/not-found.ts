import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';

@Component({
  selector: 'app-not-found',
  standalone: true,
  imports: [RouterLink],
  template: `
    <div class="not-found-container">
      <h1>404</h1>
      <h2>Page Not Found</h2>
      <p>Sorry, the page you are looking for doesn't exist or has been moved.</p>
      <a routerLink="/">Go Back Home</a>
    </div>
  `,
  styles: [
    `
      .not-found-container {
        display: flex;
        flex-direction: column;
        align-items: center;
        justify-content: center;
        height: 100vh;
        text-align: center;
        font-family: sans-serif;
      }
      h1 {
        font-size: 6rem;
        margin: 0;
        color: #e74c3c;
      }
      h2 {
        font-size: 2rem;
        margin-top: 0;
        color: #333;
      }
      p {
        color: #666;
        margin-bottom: 2rem;
      }
      a {
        padding: 10px 20px;
        background-color: #3498db;
        color: white;
        text-decoration: none;
        border-radius: 4px;
        transition: background-color 0.3s;
      }
      a:hover {
        background-color: #2980b9;
      }
    `,
  ],
})
export class NotFoundPage {}
