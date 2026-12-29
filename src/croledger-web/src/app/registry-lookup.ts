import { Component, inject, input, OnChanges, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { Api, ApiError } from './api';
import { Locale } from './locale';
import { validOwner } from './owner-lookup';

export interface Entry {
  number:string; name:string; street:string; postal:string; place:string;
  status:string; activity:string; started:string; certificate?:boolean;
}
interface Preview { entries:Entry[]; duplicate?:boolean }

@Component({
  selector:'app-registry-lookup',
  imports:[FormsModule, MatButtonModule],
  templateUrl:'./registry-lookup.html',
  styles:[':host {display:block; min-width:0; overflow-wrap:anywhere} details {padding:.6rem 0} summary {cursor:pointer} input,select {max-width:100%}']
})
export class RegistryLookup implements OnChanges {
  readonly locale = inject(Locale);
  private readonly api = inject(Api);
  readonly oib = input.required<string|null>();
  readonly owner = input(false);
  readonly initialOwner = input(false);
  readonly excluding = input<string|null>(null);
  readonly currentName = input.required<string>();
  readonly currentAddress = input<string|null>(null);
  readonly applyEntry = output<{name:string; address:string}>();
  readonly result = signal<Preview|null>(null);
  readonly selected = signal<Entry|null>(null);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly standalone = { standalone:true };
  register = 'trade';
  files:File[] = [];
  text = '';
  private revision = 0;

  ngOnChanges(changes:import('@angular/core').SimpleChanges) {
    if (changes['oib'] || changes['excluding']) this.clear(true);
  }

  clear(files=false) {
    this.revision++;
    this.result.set(null);
    this.selected.set(null);
    this.error.set('');
    this.busy.set(false);
    if (files) { this.files = []; this.text = ''; }
  }

  choose(files:FileList|null) {
    this.clear();
    this.files = Array.from(files ?? []);
    this.text = '';
  }

  address(entry:Entry) {
    return [entry.street, [entry.postal,entry.place].filter(Boolean).join(' ')].filter(Boolean).join(', ');
  }

  async load() {
    this.clear();
    const revision = this.revision;
    const oib = this.oib()?.trim();
    if (!oib || (this.initialOwner() ? !validOwner(oib) : !/^[0-9]{11}$/.test(oib))) { this.error.set('oib'); return; }
    this.busy.set(true);
    try {
      const request = { oib, register:this.register, excluding:this.excluding() };
      let data: { files?:string[]; text?:string } = {};
      if (this.register === 'trade') {
        if (this.files.length > 6 || this.files.reduce((sum,f) => sum + f.size,0) > 1000000 ||
            (!this.files.length && !this.text.trim())) throw new ApiError('registerExtractInvalid',400);
        data = this.files.length ? {files:await Promise.all(this.files.map(f => this.encode(f)))} : {text:this.text};
      }
      if (this.revision !== revision) return;
      const response = this.initialOwner()
        ? await this.api.post<Preview>('/registry/owner',{oib,...data})
        : await this.api.post<Preview>('/registry/preview',{...request,...data});
      if (this.revision !== revision) return;
      this.result.set(response);
      if (response.entries.length === 1) this.selected.set(response.entries[0]);
    } catch (e) {
      if (this.revision === revision) this.error.set(e instanceof ApiError && e.status !== 429 ? e.code : 'registerUnavailable');
    } finally {
      if (this.revision === revision) this.busy.set(false);
    }
  }

  private encode(file:File):Promise<string> {
    return new Promise((resolve,reject) => {
      const reader = new FileReader();
      reader.onerror = () => reject(new ApiError('registerExtractInvalid',400));
      reader.onload = () => resolve(String(reader.result).split(',')[1]);
      reader.readAsDataURL(file);
    });
  }

  use(entry:Entry) {
    if (this.selected() !== entry) return;
    this.applyEntry.emit({name:entry.name, address:this.address(entry) || this.currentAddress() || ''});
    this.clear(true);
  }
}
