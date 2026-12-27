import http from 'k6/http'
import { check, fail } from 'k6'

const base = 'http://gateway/api'
const warmup = Number(__ENV.WARMUP_SECONDS || 120)
const seconds = Number(__ENV.MEASURED_SECONDS || 30)
const users = Number(__ENV.USERS || 50)
const patientsWanted = 200
const json = { headers: { 'Content-Type': 'application/json' } }

export const options = {
  scenarios: {
    warmup: { executor: 'constant-vus', vus: users, duration: `${warmup}s`, gracefulStop: '0s' },
    measured: { executor: 'constant-vus', vus: users, duration: `${seconds}s`, startTime: `${warmup + 1}s` },
  },
  summaryTrendStats: ['med', 'p(95)', 'p(99)', 'max'],
  thresholds: {
    'http_reqs{scenario:measured}': ['count>0'],
    'http_req_failed{scenario:measured}': ['rate<0.01'],
    'http_req_duration{scenario:measured}': ['p(95)<1000'],
  },
}

export function setup() {
  const login = http.post(
    `${base}/auth/login`,
    JSON.stringify({ email: 'doctor@hospital.local', password: __ENV.DOCTOR_PASSWORD }),
    json,
  )
  if (login.status !== 200) fail(`sign-in returned ${login.status}`)
  const cookie = login.headers['Set-Cookie'].split(';')[0]
  const signedIn = { headers: { ...json.headers, Cookie: cookie } }

  for (let i = http.get(`${base}/patients`, signedIn).json('total'); i < patientsWanted; i++) {
    const created = http.post(
      `${base}/patients`,
      JSON.stringify({
        firstName: `Load${i}`,
        lastName: `Test${i % 20}`,
        dateOfBirth: '1980-01-01',
        sex: 'Female',
        allergies: [],
        chronicConditions: [],
      }),
      signedIn,
    )
    if (created.status !== 201) fail(`creating a patient returned ${created.status}`)
  }

  const ids = http.get(`${base}/patients`, signedIn).json('items').map((patient) => patient.id)
  return { signedIn, ids }
}

export default function ({ signedIn, ids }) {
  const id = ids[Math.floor(Math.random() * ids.length)]
  const responses = [
    http.get(`${base}/auth/me`, signedIn),
    http.get(`${base}/patients?search=Test${Math.floor(Math.random() * 20)}`, signedIn),
    http.get(`${base}/patients/${id}`, { ...signedIn, tags: { name: 'patient' } }),
    http.get(`${base}/patients/${id}/visits`, { ...signedIn, tags: { name: 'visits' } }),
  ]
  check(responses, { 'all succeeded': (all) => all.every((response) => response.status === 200) })
}

export function handleSummary({ metrics }) {
  const time = metrics['http_req_duration{scenario:measured}'].values
  const count = metrics['http_reqs{scenario:measured}'].values.count
  const failed = metrics['http_req_failed{scenario:measured}'].values.rate
  const ms = (value) => `${value.toFixed(0)} ms`
  return {
    stdout:
      `${users} users: ${(count / seconds).toFixed(0)} requests/s, median ${ms(time.med)}, ` +
      `p95 ${ms(time['p(95)'])}, p99 ${ms(time['p(99)'])}, max ${ms(time.max)}, failed ${(failed * 100).toFixed(2)}%\n`,
  }
}
