import { Component, model, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { IconComponent } from '../../../../shared/components/icon/icon';
import { LOCATIONS } from '../../data/locations';

@Component({
  selector: 'app-vieclam24h-panel',
  standalone: true,
  imports: [FormsModule, IconComponent],
  templateUrl: './vieclam24h-panel.html',
  styleUrl: './vieclam24h-panel.scss',
})
export class Vieclam24hPanelComponent {
  readonly keyword = model('');
  readonly jobType = model('');
  readonly province = model('');
  readonly district = model('');
  readonly searchRequested = output<void>();

  readonly provinces = LOCATIONS;

  get districts(): string[] {
    return this.provinces.find((p) => p.province === this.province())?.districts ?? [];
  }

  onProvinceChange(): void {
    this.district.set('');
  }
}
