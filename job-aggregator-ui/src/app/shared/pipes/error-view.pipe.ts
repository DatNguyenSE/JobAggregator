import { Pipe, PipeTransform } from '@angular/core';
import { describeError, describeMessage, ErrorView } from '../../core/errors/error-view';

/**
 * `error() | errorView` gives a state panel its headline, explanation and next steps.
 * Accepts the user-facing message a page already keeps, or the raw error.
 */
@Pipe({ name: 'errorView' })
export class ErrorViewPipe implements PipeTransform {
  transform(value: unknown): ErrorView | null {
    if (value === null || value === undefined || value === '') return null;
    return typeof value === 'string' ? describeMessage(value) : describeError(value);
  }
}
