import {
  afterNextRender,
  Component,
  effect,
  ElementRef,
  input,
  OnDestroy,
  viewChild,
} from '@angular/core';
import {
  BarController,
  BarElement,
  CategoryScale,
  Chart,
  ChartConfiguration,
  ChartType,
  Filler,
  Legend,
  LinearScale,
  LineController,
  LineElement,
  PointElement,
  Tooltip,
} from 'chart.js';

Chart.register(
  BarController,
  BarElement,
  LineController,
  LineElement,
  PointElement,
  CategoryScale,
  LinearScale,
  Tooltip,
  Legend,
  Filler,
);

/** A thin Chart.js wrapper: redraws when data or options change, cleans up on destroy. */
@Component({
  selector: 'app-chart',
  template: `<div class="wrap" [style.height]="height()">
    <canvas #canvas role="img" [attr.aria-label]="ariaLabel()"></canvas>
  </div>`,
  styles: `
    .wrap {
      position: relative;
      width: 100%;
    }
  `,
})
export class ChartComponent implements OnDestroy {
  readonly type = input.required<ChartType>();
  readonly data = input.required<ChartConfiguration['data']>();
  readonly options = input<ChartConfiguration['options']>({});
  readonly height = input('260px');
  readonly ariaLabel = input('');

  private readonly canvas = viewChild.required<ElementRef<HTMLCanvasElement>>('canvas');
  private chart: Chart | null = null;
  private ready = false;

  constructor() {
    afterNextRender(() => {
      this.ready = true;
      this.draw();
    });
    effect(() => {
      // Read the inputs so the effect re-runs when they change.
      this.type();
      this.data();
      this.options();
      if (this.ready) {
        this.draw();
      }
    });
  }

  private draw(): void {
    const ctx = this.canvas().nativeElement.getContext('2d');
    if (!ctx) {
      return; // jsdom in unit tests has no canvas.
    }
    this.chart?.destroy();
    this.chart = new Chart(ctx, { type: this.type(), data: this.data(), options: this.options() });
  }

  ngOnDestroy(): void {
    this.chart?.destroy();
  }
}
