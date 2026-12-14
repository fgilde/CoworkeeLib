import assert from 'node:assert/strict';
import { test } from 'node:test';
import { readFileSync } from 'node:fs';
import { ApiError, apiRequest, createCoworkeeClient, problemMessage, unwrap } from '../src/index.ts';

type Call = { url: string; headers: Headers; method: string; body?: unknown };

function fakeFetch(answer: Response, calls: Call[]): typeof fetch {
  return (async (input: RequestInfo | URL, init?: RequestInit) => {
    const request = input instanceof Request ? input : new Request(String(input), init);
    calls.push({ url: request.url, headers: request.headers, method: request.method, body: init?.body });
    return answer.clone();
  }) as typeof fetch;
}

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } });

test('requests through the BFF carry the CSRF header, with a token the bearer instead', async () => {
  const calls: Call[] = [];
  await apiRequest('/api/v1/identity/me', { method: 'PUT', body: '{}' }, { baseUrl: 'https://app.test', fetch: fakeFetch(json({}), calls) });
  await apiRequest('/api/v1/identity/me', {}, { baseUrl: 'https://app.test', token: () => 'key', fetch: fakeFetch(json({}), calls) });

  assert.equal(calls[0].headers.get('X-CSRF'), '1');
  assert.equal(calls[0].headers.get('Content-Type'), 'application/json');
  assert.equal(calls[1].headers.get('Authorization'), 'Bearer key');
  assert.equal(calls[1].headers.get('X-CSRF'), null);
});

test('failures become ApiError with the validation messages', async () => {
  const problem = { title: 'One or more validation errors occurred.', code: 'validation', errors: { Name: ['Name must not be empty.'] } };

  await assert.rejects(apiRequest('/api/v1/files/folders', { method: 'POST', body: '{}' }, { baseUrl: 'https://app.test', fetch: fakeFetch(json(problem, 400), []) }),
    (error: unknown) => error instanceof ApiError && error.status === 400 && error.code === 'validation' && error.message === 'Name must not be empty.');
  assert.equal(problemMessage(404), 'The API answered 404.');
  assert.equal(problemMessage(409, { title: 'Conflict', detail: 'The name is taken.' }), 'The name is taken.');
});

test('204 gives nothing, text stays text', async () => {
  assert.equal(await apiRequest('/x', {}, { baseUrl: 'https://app.test', fetch: fakeFetch(new Response(null, { status: 204 }), []) }), undefined);
  assert.equal(await apiRequest('/x', {}, { baseUrl: 'https://app.test', fetch: fakeFetch(new Response('hi', { headers: { 'content-type': 'text/plain' } }), []) }), 'hi');
});

test('the typed client sends the CSRF header and unwrap returns the data', async () => {
  const calls: Call[] = [];
  const api = createCoworkeeClient({ baseUrl: 'https://app.test', fetch: fakeFetch(json({ folders: [], files: [], canUpload: true, canManage: false }), calls) });

  const content = unwrap(await api.GET('/api/v1/files/folders/content', { params: { query: { folderId: undefined } } }));

  assert.equal(content.canUpload, true);
  assert.equal(calls[0].url, 'https://app.test/api/v1/files/folders/content');
  assert.equal(calls[0].headers.get('X-CSRF'), '1');
});

test('the OpenAPI document names the sign-in provider endpoints', async () => {
  const document = JSON.parse(readFileSync(new URL('../openapi.json', import.meta.url), 'utf8'));
  assert.ok(document.paths['/api/v1/identity/sign-in-providers'].get);
  assert.ok(document.paths['/api/v1/identity/sign-in-providers'].post);
  assert.ok(document.paths['/api/v1/identity/sign-in-providers/{id}'].put);
  assert.ok(document.paths['/api/v1/identity/sign-in-providers/{id}'].delete);
  assert.ok(document.paths['/api/v1/identity/sign-in-providers/{id}/label'].put);
  assert.ok(document.paths['/api/v1/identity/sign-in-providers/order'].put);
  assert.equal(document.components.schemas.SignInProviderDto.properties.clientSecret, undefined);

  const calls: Call[] = [];
  const api = createCoworkeeClient({ baseUrl: 'https://app.test', fetch: fakeFetch(json({ scheme: 'google', buttonLabel: 'Google' }), calls) });
  const provider = unwrap(await api.PUT('/api/v1/identity/sign-in-providers/{id}/label', { params: { path: { id: '7d9b4a52-1f7e-4c55-9a43-0f1d1c2b3a4e' } }, body: { buttonLabel: 'Google' } }));

  assert.equal(provider.buttonLabel, 'Google');
  assert.equal(calls[0].url, 'https://app.test/api/v1/identity/sign-in-providers/7d9b4a52-1f7e-4c55-9a43-0f1d1c2b3a4e/label');
  assert.equal(calls[0].method, 'PUT');
});

test('the OpenAPI document names the user field endpoints', async () => {
  const document = JSON.parse(readFileSync(new URL('../openapi.json', import.meta.url), 'utf8'));
  assert.ok(document.paths['/api/v1/identity/user-fields'].get);
  assert.ok(document.paths['/api/v1/identity/user-fields'].post);
  assert.ok(document.paths['/api/v1/identity/user-fields/admin'].get);
  assert.ok(document.paths['/api/v1/identity/user-fields/order'].put);
  assert.ok(document.paths['/api/v1/identity/user-fields/{key}'].put);
  assert.ok(document.paths['/api/v1/identity/user-fields/{key}/override'].delete);
  assert.ok(document.paths['/api/v1/identity/user-fields/{key}/archive'].post);
  assert.ok(document.paths['/api/v1/identity/user-fields/{key}/restore'].post);
  assert.ok(document.paths['/api/v1/identity/user-fields/{key}/values'].delete);
  assert.ok(document.components.schemas.UserDto.properties.properties);

  const calls: Call[] = [];
  const api = createCoworkeeClient({ baseUrl: 'https://app.test', fetch: fakeFetch(json([{ key: 'company', label: 'Company', type: 'Text' }]), calls) });
  const fields = unwrap(await api.GET('/api/v1/identity/user-fields'));

  assert.equal(fields[0].key, 'company');
  assert.equal(calls[0].url, 'https://app.test/api/v1/identity/user-fields');
});

test('the OpenAPI document names the sign-in templates endpoint', async () => {
  const document = JSON.parse(readFileSync(new URL('../openapi.json', import.meta.url), 'utf8'));
  assert.ok(document.paths['/api/v1/themes/sign-in-templates'].get);
  assert.ok(document.components.schemas.SignInBlocks.enum.includes('LanguageSwitch'));

  const calls: Call[] = [];
  const template = { name: 'Harbor', displayName: 'Harbor', description: null, thumbnailUrl: null, baseLayout: 'Card', supports: ['Font', 'CardLogo'] };
  const api = createCoworkeeClient({ baseUrl: 'https://app.test', fetch: fakeFetch(json([template]), calls) });
  const templates = unwrap(await api.GET('/api/v1/themes/sign-in-templates'));

  assert.equal(templates[0].baseLayout, 'Card');
  assert.deepEqual(templates[0].supports, ['Font', 'CardLogo']);
  assert.equal(calls[0].url, 'https://app.test/api/v1/themes/sign-in-templates');
});

test('the OpenAPI document names the environment endpoints', async () => {
  const document = JSON.parse(readFileSync(new URL('../openapi.json', import.meta.url), 'utf8'));
  assert.ok(document.paths['/api/v1/admin/environment'].get);
  assert.ok(document.paths['/api/v1/admin/environment/{resource}/value'].post);

  const calls: Call[] = [];
  const api = createCoworkeeClient({ baseUrl: 'https://app.test', fetch: fakeFetch(json({ value: 'fake' }), calls) });
  const value = unwrap(await api.POST('/api/v1/admin/environment/{resource}/value', { params: { path: { resource: 'demo-api' } }, body: { name: 'Mail__Smtp__Password', purpose: 'copy', kind: 'Project' } }));

  assert.equal(value.value, 'fake');
  assert.equal(calls[0].url, 'https://app.test/api/v1/admin/environment/demo-api/value');
  assert.equal(calls[0].method, 'POST');
});
