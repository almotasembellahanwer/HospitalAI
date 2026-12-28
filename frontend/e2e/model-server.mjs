import { createServer } from 'node:http'

const models = ['unsloth/Qwen3.5-4B-GGUF', 'unsloth/stand-in-second-GGUF']

function answer({ messages, response_format: format }) {
  const [system, prompt] = messages.map((message) => message.content)
  const title = system.includes('Arabic') ? '\u0646\u0635 \u062a\u062c\u0631\u064a\u0628\u064a' : 'Stand-in text'
  if (!format) return `${title}\n${prompt.split('<<<VISITS')[0].trim()}`
  const notes = prompt.split('<<<RAW_NOTES')[1].split('RAW_NOTES>>>')[0].trim()
  return JSON.stringify({ subjective: `${title}: ${notes}`, objective: title, assessment: title, plan: title })
}

createServer(async (request, response) => {
  const chunks = []
  for await (const chunk of request) chunks.push(chunk)
  const send = (body) => {
    response.writeHead(200, { 'Content-Type': 'application/json' })
    response.end(JSON.stringify(body))
  }
  if (request.url === '/v1/models') return send({ data: models.map((id) => ({ id })) })
  if (request.url === '/v1/chat/completions') {
    const content = answer(JSON.parse(Buffer.concat(chunks).toString('utf8')))
    return send({ choices: [{ message: { role: 'assistant', content } }] })
  }
  response.writeHead(404).end()
}).listen(8081, '0.0.0.0')
