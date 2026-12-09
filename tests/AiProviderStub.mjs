import { appendFileSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:http';

const [ready, captured] = process.argv.slice(2);
const server = createServer(async (request, response) => {
  if (request.method !== 'POST' || request.url !== '/v1/responses' ||
    !/^Bearer [a-f0-9]{32}$/.test(request.headers.authorization ?? '')) {
    response.writeHead(401).end();
    return;
  }

  const chunks = [];
  for await (const chunk of request) chunks.push(chunk);
  const payload = JSON.parse(Buffer.concat(chunks).toString('utf8'));
  appendFileSync(captured, JSON.stringify(payload) + '\n');

  const { title } = JSON.parse(payload.input);
  if (title.includes('prueba-error')) {
    response.writeHead(503).end('detalle privado que no debe aparecer en el portal');
    return;
  }
  if (title.includes('prueba-timeout')) await new Promise((resolve) => setTimeout(resolve, 2200));

  const insufficient = title.includes('insuficiente');
  const generated = payload.text?.format?.name === 'incident_proposal' ? JSON.stringify({
    complexity: insufficient ? 'Insufficient' : title.includes('complejo') ? 'Complex' : 'Simple',
    impact: 'Low', urgency: 'Low', summary: 'Resumen de prueba.',
    body: insufficient ? '' : 'Borrador del proveedor.', sourceIndexes: insufficient ? [] : [1],
  }) : 'Resultado simulado con evidencia.';

  response.writeHead(200, { 'Content-Type': 'application/json' }).end(JSON.stringify({
    status: 'completed',
    output: [
      { type: 'reasoning' },
      { type: 'message', content: [{ type: 'output_text', text: generated }] },
    ],
    usage: title.includes('sinconsumo') ? { input_tokens: 80 } : { input_tokens: 80, output_tokens: 12 },
  }));
});

server.listen(0, '127.0.0.1', () => writeFileSync(ready, String(server.address().port)));
