import { Component, Injectable, inject, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { Api, DashboardData, RequestState } from './api';
import { Locale } from './locale';
import type { Coverage } from './revolut';

type Choice = 'new'|'import'|'numbers'|'later';
interface Plan {
  choice:Choice|null; invoices:boolean; unpaid:boolean; statements:boolean;
  account:string; currency:string; from:string; to:string;
}

// Keep navigation choices in memory only. Never infer a decision from an empty archive.
@Injectable({providedIn:'root'})
export class PriorPlan {
  private readonly api=inject(Api);
  private session=this.api.session();
  private plan=this.blank();
  private blank():Plan {
    const today=this.api.session()?.today??'';
    return {choice:null,invoices:false,unpaid:false,statements:false,account:'MAIN',currency:'GBP',
      from:today.slice(0,4)+'-01-01',to:today};
  }
  current(){
    if(this.session!==this.api.session()){
      this.session=this.api.session();
      this.plan=this.blank();
    }
    return this.plan;
  }
}

@Component({
  selector:'app-prior-activity',
  imports:[RouterLink,FormsModule,MatButtonModule],
  templateUrl:'./prior-activity.html',
  styles:[`
    :host {display:block;min-width:0;overflow-wrap:anywhere}
    .choices {display:flex;flex-wrap:wrap;gap:.6rem;margin-block:1rem}
    .choices button {border-radius:.7rem;border:1px solid var(--line);padding:.75rem;
      background:white;color:var(--ink);cursor:pointer;text-align:left;white-space:normal}
    .choices button[aria-pressed=true]{border-color:#006657;background:var(--accent-bg)}
    .actions,.form-grid,.check,h3 {margin-block:1rem}
    input,select,label {min-width:0;max-width:100%}
  `]
})
export class PriorActivity {
  readonly api=inject(Api);
  readonly locale=inject(Locale);
  readonly plan=inject(PriorPlan).current();
  readonly billing=output<void>();
  readonly state=new RequestState();
  readonly report=signal<Coverage|null>(null);
  readonly balances=signal<DashboardData['balances']>([]);
  readonly batches=signal<{id:string;savedAt:string;added:number;duplicates:number}[]>([]);
  readonly choices:Choice[]=['new','import','numbers','later'];
  hr(){return this.locale.language()==='hr';}
  label(key:Choice){
    return {
      new:['Tek počinjem','New business'],import:['Uvezi ranije podatke','Import history'],
      numbers:['Samo nastavi numeraciju','Continue numbering only'],later:['Odluči kasnije','Decide later']
    }[key][this.hr()?0:1];
  }
  valid(){
    const p=this.plan;
    return (p.invoices||p.unpaid||p.statements) && (!p.statements||
      (p.account.trim() && p.from && p.to && p.from<=p.to));
  }
  readonly reviewed=signal(false);
  reset(){this.reviewed.set(false);this.report.set(null);this.state.error.set(null);}
  review(){
    if(!this.valid())return;
    return this.state.run(async()=>{
      this.reset();
      const p=this.plan;
      if(p.statements) {
        const query=new URLSearchParams({account:p.account.trim(),currency:p.currency});
        this.report.set(await this.api.get<Coverage>('/receipts/revolut/coverage?'+query));
      }
      if(p.invoices||p.unpaid){
        this.batches.set(await this.api.get<{id:string;savedAt:string;added:number;duplicates:number}[]>('/imports/history?page=1'));
        this.balances.set((await this.api.get<DashboardData>('/dashboard')).balances);
      }
      this.reviewed.set(true);
    });
  }
  gaps(report:Coverage){
    const gaps:string[]=[];
    const day=(date:string,delta:number)=>new Date(Date.parse(date)+delta*86400000).toISOString().slice(0,10);
    let cursor=this.plan.from;
    for(const window of report.windows){
      if(!window.from||!window.to||window.to<cursor||window.from>this.plan.to)continue;
      if(window.from>cursor)gaps.push(cursor+' – '+day(window.from,-1));
      if(window.to>=this.plan.to)return gaps;
      cursor=day(window.to,1);
    }
    gaps.push(cursor+' – '+this.plan.to);
    return gaps;
  }
}
