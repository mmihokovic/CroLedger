import { Component, inject, input } from '@angular/core';
import { ControlContainer, FormsModule, NgForm } from '@angular/forms';
import { ApiError, decimalInput } from './api';
import { Locale, Message } from './locale';

export type FormValues = Record<string, string>;
export interface FieldChoice { value: string; label?: Message; text?: string; }
export interface CompanyField {
  key: string;
  label: Message;
  type?: 'date' | 'month' | 'time' | 'decimal' | 'checkbox';
  optional?: boolean;
  choices?: readonly FieldChoice[];
}

@Component({
  selector: 'app-company-fields',
  imports: [FormsModule],
  viewProviders: [{ provide: ControlContainer, useExisting: NgForm }],
  template: `
    <div class="form-grid">
      @let model = values();
      @for (field of fields(); track field.key) {
        @if (field.type === 'checkbox') {
          <label class="check">
            <input [name]="prefix() + field.key" type="checkbox" [ngModel]="model[field.key] === 'true'"
                   (ngModelChange)="model[field.key] = $event ? 'true' : 'false'">{{ locale.t(field.label) }}
          </label>
        } @else {
          <label>{{ locale.t(field.label) }}
            @if (field.choices; as options) {
              <select [name]="prefix() + field.key" [required]="!field.optional" [(ngModel)]="model[field.key]">
                <option value=""></option>
                @for (option of options; track option.value) {
                  <option [value]="option.value">{{ option.label ? locale.t(option.label) : option.text }}</option>
                }
              </select>
            } @else {
              <input [name]="prefix() + field.key" [type]="field.type === 'decimal' ? 'text' : field.type ?? 'text'"
                     [attr.inputmode]="field.type === 'decimal' ? 'decimal' : null"
                     [required]="!field.optional" maxlength="250" [(ngModel)]="model[field.key]">
            }
          </label>
        }
      }
    </div>
  `,
})
export class CompanyFields {
  readonly locale = inject(Locale);
  readonly fields = input.required<readonly CompanyField[]>();
  readonly values = input.required<FormValues>();
  readonly prefix = input('');
}

export function optionalDecimal(value: string | undefined): string | null {
  return value ? decimalInput(value) || null : null;
}

export async function attachment(file: File | null, error = 'bookDocumentRequired'): Promise<{name: string; content: string}> {
  if (!file || file.size > 1_000_000) throw new ApiError(error, 400);
  const content = await new Promise<string>((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result).split(',', 2)[1]);
    reader.onerror = () => reject(new ApiError(error, 400));
    reader.readAsDataURL(file);
  });
  return { name: file.name, content };
}

export function downloadAttachment(file: {name: string; content: string}, mediaType: string): void {
  const bytes = Uint8Array.from(atob(file.content), character => character.charCodeAt(0));
  const url = URL.createObjectURL(new Blob([bytes], { type: mediaType }));
  const link = document.createElement('a');
  link.href = url;
  link.download = file.name;
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 1_000);
}
