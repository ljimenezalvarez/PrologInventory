import { CommonModule, CurrencyPipe, DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { environment } from '../environments/environment';

interface InventoryRecord {
  id: number;
  name: string;
  category: string;
  price: number;
  quantity: number;
  lastUpdated: string;
}

interface InventoryCategory {
  category: string;
  totalInventoryValue: number;
  availableRecordCount: number;
  mostRecentlyUpdated: InventoryRecord;
  items: InventoryRecord[];
}

interface InventoryResponse {
  categories: InventoryCategory[];
}

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [CommonModule, FormsModule, CurrencyPipe, DatePipe, DecimalPipe],
  templateUrl: './app.component.html',
  styleUrl: './app.component.scss',
})
export class AppComponent {
  private readonly http = inject(HttpClient);
  readonly data = signal<InventoryResponse | null>(null);
  readonly loading = signal(false);
  readonly error = signal('');
  readonly search = signal('');
  readonly selectedCategory = signal('All categories');
  readonly categories = computed(() => this.data()?.categories ?? []);
  readonly categoryNames = computed(() => ['All categories', ...this.categories().map((category) => category.category)]);
  readonly filteredCategories = computed(() => {
    const selected = this.selectedCategory();
    const query = this.search().trim().toLowerCase();
    return this.categories()
      .filter((category) => selected === 'All categories' || category.category === selected)
      .map((category) => ({
        ...category,
        items: category.items.filter((item) =>
          !query || `${item.name} ${item.category} ${item.id}`.toLowerCase().includes(query),
        ),
      }))
      .filter((category) => category.items.length > 0 || (!query && selected !== 'All categories'));
  });
  readonly itemCount = computed(() => this.categories().reduce((sum, category) => sum + category.items.length, 0));
  readonly totalValue = computed(() => this.categories().reduce((sum, category) => sum + category.totalInventoryValue, 0));

  constructor() {
    this.loadInventory();
  }

  loadInventory(): void {
    this.loading.set(true);
    this.error.set('');
    this.http.get<InventoryResponse>(`${environment.apiBaseUrl}api/inventory/aggregation`).subscribe({
      next: (response) => {
        this.data.set(response);
        this.loading.set(false);
      },
      error: (error: { error?: { error?: string }; message?: string }) => {
        this.error.set(error.error?.error ?? 'Could not connect to the inventory API. Check that the API is running and try again.');
        this.loading.set(false);
      },
    });
  }
}
