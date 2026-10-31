/** A page-level message of My Server Details, shown above the tabs. */
export interface DetailsNotice {
  tone: 'error' | 'success' | 'info'
  message: string
}
