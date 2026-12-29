const arabic = /\p{Script=Arabic}/u

const firstLetter = (name: string) => (Array.from(name.trim())[0] ?? '').toUpperCase()

export function initials(firstName: string, lastName: string) {
  if (arabic.test(firstName) || arabic.test(lastName)) return firstLetter(firstName)
  return firstLetter(firstName) + firstLetter(lastName)
}
