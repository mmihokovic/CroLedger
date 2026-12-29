import { DestroyRef, inject, signal } from '@angular/core';
import { Api, Taxpayer } from './api';
import type { Entry } from './registry-lookup';

export function validOwner(value:string) {
  if (!/^[0-9]{11}$/.test(value) || value === '00000000000') return false;
  let remainder = 10;
  for (const digit of value.slice(0,10)) {
    remainder = (((remainder + Number(digit)) % 10 || 10) * 2) % 11;
  }
  return (11 - remainder) % 10 === Number(value[10]);
}

export class OwnerLookup {
  private readonly api = inject(Api);
  private timer?: ReturnType<typeof setTimeout>;
  private revision = 0;
  private filled?: {name:string; address:string};
  readonly entries = signal<Entry[]>([]);
  readonly selected = signal<Entry|null>(null);
  readonly status = signal<''|'ownerLoading'|'ownerMissing'|'ownerUnavailable'|'ownerSource'>('');

  constructor() {
    inject(DestroyRef).onDestroy(() => this.reset());
  }

  reset(profile?:Taxpayer) {
    clearTimeout(this.timer);
    this.revision++;
    this.entries.set([]);
    this.status.set('');
    this.selected.set(null);
    if (profile && this.filled) {
      if (profile.name === this.filled.name) profile.name = '';
      if (profile.address === this.filled.address) profile.address = '';
    }
    this.filled = undefined;
  }

  applyReviewed(profile:Taxpayer, value:{name:string; address:string}) {
    const preserveAddress = profile.address === value.address && this.filled?.address !== value.address;
    this.reset();
    this.filled = {name:value.name, address:preserveAddress ? '' : value.address};
    profile.name = value.name;
    profile.address = value.address;
  }

  start(profile:Taxpayer) {
    this.reset(profile);
    const oib = profile.oib;
    if (profile.form !== 'obrt' || !validOwner(oib)) return;
    this.status.set('ownerLoading');
    const revision = this.revision;
    this.timer = setTimeout(async () => {
      try {
        const {entries} = await this.api.post<{entries:Entry[]}>('/registry/owner',{oib});
        if (revision !== this.revision) return;
        this.status.set(entries.length ? 'ownerSource' : 'ownerMissing');
        this.entries.set(entries);
        if (entries.length === 1) this.choose(profile,entries[0]);
      } catch {
        if (revision === this.revision) this.status.set('ownerUnavailable');
      }
    },350);
  }

  address(e:Entry) {
    return [e.street,[e.postal,e.place].filter(Boolean).join(' ')].filter(Boolean).join(', ');
  }

  choose(profile:Taxpayer, entry:Entry, replace=false) {
    if (!this.entries().includes(entry)) return;
    this.selected.set(entry);
    const address = this.address(entry);
    const nameFree = replace || !profile.name || profile.name === this.filled?.name;
    const addressFree = replace || !profile.address || profile.address === this.filled?.address;
    if (nameFree) profile.name = entry.name;
    if (addressFree && (address || !replace)) profile.address = address;
    this.filled = {name:nameFree ? entry.name : '', address:addressFree ? address : ''};
  }
}
