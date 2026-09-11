import FingerprintJS from '@fingerprintjs/fingerprintjs'

const fingerprint = FingerprintJS.load()

/** A pseudonymous, client-generated identifier used only to bind short-lived login challenges. */
export async function getLoginDeviceId(): Promise<string> {
  try {
    return (await fingerprint).get().then((result) => result.visitorId)
  } catch {
    // Privacy extensions may block fingerprinting. The captcha remains usable with IP/session binding.
    return ''
  }
}
