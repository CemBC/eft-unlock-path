import type { ApiClientError } from './client'

const messages: Record<string, string> = {
  backend_unavailable: 'The backend is unavailable. Check that the local API is running and try again.',
  data_not_initialized: 'Game data has not been imported yet. Try again after the first data sync.',
  item_not_found: 'This item is no longer available in the local data.',
  unlock_option_not_found: 'This unlock option is no longer available. Reload the trader options and choose again.',
  offer_selection_required: 'Choose a trader unlock option before loading the quest path.',
  invalid_response: 'The backend returned an unexpected response. Try again.',
  invalid_search: 'Use no more than 100 characters and 12 search terms.',
  invalid_item_id: 'The selected item identifier is invalid.',
  invalid_offer_id: 'The selected unlock option identifier is invalid.',
  acquisition_method_not_found: 'This acquisition method is no longer available. Reload the item methods and choose again.',
  method_selection_required: 'Choose an acquisition method before loading its path.',
  invalid_method_id: 'The selected acquisition method identifier is invalid.',
  internal_error: 'The backend could not complete the request. Try again.',
  rate_limit_exceeded: 'Too many requests. Wait briefly and try again.',
  seasonal_admin_rate_limit_exceeded: 'Seasonal preview/import rate limit reached. Wait a few seconds and try again.',
  invalid_credentials: 'Invalid credentials.',
  admin_login_rate_limited: 'Too many login attempts. Wait 15 minutes and try again.',
  admin_unauthorized: 'Your admin session has ended. Log in again.',
  invalid_csrf: 'The security check expired. Refresh the page and try again.',
  sync_already_running: 'A synchronization is already running.',
  sync_failed: 'Synchronization failed. The last-known-good data remains active.',
}

export function errorMessage(error: ApiClientError): string {
  return messages[error.code] ?? 'The request could not be completed. Try again.'
}
