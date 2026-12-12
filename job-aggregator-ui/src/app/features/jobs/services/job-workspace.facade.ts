import { Injectable, inject, OnDestroy } from '@angular/core';
import { Subject, Subscription, Observable } from 'rxjs';
import { JobService } from './job.service';
import { JobSearchResponse, SearchCriteriaDto } from '../models/job.model';
/** How often a running scrape is polled. Short enough that found jobs appear one at a time. */
const POLL_MS = 1800;
export type JobRunEvent =
  | { kind: 'response'; response: JobSearchResponse; scraped: boolean }
  | { kind: 'error'; message: string; terminal: boolean };
/** Component-scoped run orchestration. Never shared between user and admin workspaces. */
@Injectable()
export class JobWorkspaceFacade implements OnDestroy {
  private readonly api = inject(JobService);
  private readonly eventsSubject = new Subject<JobRunEvent>();
  readonly events = this.eventsSubject.asObservable();
  private requestId: string | null = null;
  private generation = 0;
  private startedAt = 0;
  private timer?: ReturnType<typeof setTimeout>;
  private request?: Subscription;
  private polling?: Subscription;
  private scrapeKey?: string;
  private scrapePayload?: string;
  private running = false;
  private destroyed = false;
  cancel(): void {
    this.generation++;
    clearTimeout(this.timer);
    this.request?.unsubscribe();
    this.polling?.unsubscribe();
    this.running = false;
    this.requestId = null;
  }
  execute(input: SearchCriteriaDto, scrape: boolean): void {
    this.cancel();
    this.startedAt = Date.now();
    this.running = true;
    const payload = JSON.stringify(input);
    if (scrape && (payload !== this.scrapePayload || !this.scrapeKey)) {
      this.scrapePayload = payload;
      this.scrapeKey = crypto.randomUUID();
    }
    this.dispatch(
      scrape ? this.api.scrapeJobs(input, this.scrapeKey!) : this.api.searchJobs(input),
      scrape,
    );
  }
  resume(requestId: string): void {
    this.cancel();
    this.requestId = requestId;
    this.startedAt = Date.now();
    this.running = true;
    this.dispatch(this.api.getSearchStatus(requestId), false);
  }
  /** Reprocesses one run's saved data (no new scrape) and follows it until it settles. */
  retryRun(requestId: string): void {
    if (this.destroyed) return;
    this.cancel();
    this.requestId = requestId;
    this.startedAt = Date.now();
    this.running = true;
    this.dispatch(this.api.retryProcessing(requestId), false);
  }
  retry(): void {
    if (!this.requestId || this.running || this.destroyed) return;
    this.startedAt = Date.now();
    this.running = true;
    this.dispatch(this.api.retryProcessing(this.requestId), false);
  }
  private dispatch(operation: Observable<JobSearchResponse>, scraped: boolean): void {
    const generation = this.generation;
    this.request = operation.subscribe({
      next: (response) => {
        if (!this.current(generation)) return;
        if (scraped) {
          this.scrapeKey = undefined;
          this.scrapePayload = undefined;
        }
        this.accept(response, scraped);
        if (this.running) this.schedule(POLL_MS);
      },
      error: (error: unknown) => {
        if (this.current(generation)) this.fail(error, true);
      },
    });
  }
  private accept(response: JobSearchResponse, scraped: boolean): void {
    this.requestId = response.requestId ?? this.requestId;
    this.running = response.isScraping;
    this.eventsSubject.next({ kind: 'response', response, scraped });
    if (this.running && !this.requestId)
      this.fail(
        new Error('Máy chủ chưa trả mã tác vụ để theo dõi. Vui lòng tải lại dữ liệu.'),
        true,
      );
  }
  private schedule(delay: number): void {
    clearTimeout(this.timer);
    this.timer = setTimeout(() => this.poll(), delay);
  }
  private current(generation: number): boolean {
    return !this.destroyed && generation === this.generation;
  }
  private poll(): void {
    if (!this.requestId || !this.running || this.destroyed) return;
    if (Date.now() - this.startedAt >= 600000) {
      this.fail(
        new Error(
          'Chưa nhận được kết quả cào bổ sung. Bạn có thể tìm lại; các việc làm đã có vẫn được giữ.',
        ),
        true,
      );
      return;
    }
    const generation = this.generation;
    this.polling = this.api.getSearchStatus(this.requestId).subscribe({
      next: (response) => {
        if (this.current(generation)) this.accept(response, false);
      },
      error: (error: unknown) => {
        if (!this.current(generation)) return;
        const status = error instanceof Error && 'status' in error ? Number(error.status) : 0;
        const terminal = [400, 401, 403, 404].includes(status);
        this.fail(error, terminal);
        if (!terminal) this.schedule(5000);
      },
      complete: () => {
        if (this.current(generation) && this.running) this.schedule(POLL_MS);
      },
    });
  }
  private fail(error: unknown, terminal: boolean): void {
    if (terminal) this.running = false;
    this.eventsSubject.next({
      kind: 'error',
      terminal,
      message: error instanceof Error ? error.message : 'Không thể tải dữ liệu. Vui lòng thử lại.',
    });
  }
  ngOnDestroy(): void {
    this.destroyed = true;
    this.cancel();
    this.eventsSubject.complete();
  }
}
