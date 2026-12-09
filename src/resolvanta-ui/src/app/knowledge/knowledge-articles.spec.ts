import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { IncidentSession } from '../incidents/incident-session';
import { ArticleEditor } from './article-editor';
import { ArticleReader } from './article-reader';
import { KnowledgeApi, ManagedArticle } from './knowledge-api';

async function renderChanges<T>(fixture: ComponentFixture<T>) {
  await new Promise<void>((resolve) => setTimeout(resolve, 0));
  fixture.detectChanges();
  await fixture.whenStable();
}

describe('Knowledge articles', () => {
  const route = { paramMap: of(convertToParamMap({ articleId: 'article-test' })) };

  it('keeps publication unavailable while edits are unsaved and publishes the saved draft version', async () => {
    let current: ManagedArticle = {
      id: 'article-test', audience: 'Shared', companyName: null, archivedAt: null, draftTitle: 'Guía original',
      draftBody: 'Contenido publicado', draftPending: false, publishedNumber: 1, version: 3,
    };
    const update = vi.fn(async (_id: string, operation: string, body: { title?: string }) => {
      current = operation === 'borrador'
        ? { ...current, draftTitle: body.title!, version: 4, draftPending: true }
        : { ...current, publishedNumber: 2, version: 5, draftPending: false };
    });
    await TestBed.configureTestingModule({
      imports: [ArticleEditor],
      providers: [
        provideRouter([]), { provide: ActivatedRoute, useValue: route },
        { provide: IncidentSession, useValue: { technician: () => true, admin: () => false } },
        { provide: KnowledgeApi, useValue: { draft: async () => current, update } },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(ArticleEditor);
    fixture.detectChanges();
    await renderChanges(fixture);

    const element = fixture.nativeElement as HTMLElement;
    const publish = () => [...element.querySelectorAll<HTMLButtonElement>('button')]
      .find((button) => button.textContent?.trim() === 'Publicar versión')!;
    const title = element.querySelector<HTMLInputElement>('input[name="title"]')!;
    title.value = 'Guía revisada';
    title.dispatchEvent(new Event('input'));
    await renderChanges(fixture);
    expect(publish().disabled).toBe(true);
    element.querySelector<HTMLButtonElement>('button[type="submit"]')!.click();
    await renderChanges(fixture);
    expect(update).toHaveBeenCalledWith('article-test', 'borrador', {
      version: 3, title: 'Guía revisada', body: 'Contenido publicado', autoReply: '',
    });
    expect(publish().disabled).toBe(false);
    publish().click();
    await renderChanges(fixture);
    expect(update).toHaveBeenCalledWith('article-test', 'publicar', { version: 4 });
    expect(element.textContent).toContain('Versión publicada 2');
  });

  it('renders the published text literally and shows its version', async () => {
    await TestBed.configureTestingModule({
      imports: [ArticleReader],
      providers: [
        provideRouter([]), { provide: ActivatedRoute, useValue: route },
        { provide: KnowledgeApi, useValue: { published: async () => ({
          id: 'article-test', number: 2, title: 'Guía revisada', body: '<b>Texto de ejemplo</b>',
          publishedAt: '2026-01-02T10:00:00Z',
        }) } },
      ],
    }).compileComponents();

    const fixture = TestBed.createComponent(ArticleReader);
    fixture.detectChanges();
    await renderChanges(fixture);
    const element = fixture.nativeElement as HTMLElement;
    expect(element.textContent).toContain('Versión 2');
    expect(element.querySelector('article')?.textContent).toContain('<b>Texto de ejemplo</b>');
    expect(element.querySelector('article b')).toBeNull();
  });
});
