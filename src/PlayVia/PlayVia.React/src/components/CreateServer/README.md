# Create Server components

Keep Create Server wizard state and page-specific step sections here. The
wizard route pages own fetching, loading, and error orchestration; sections read
their selections and actions from the wizard context without section props.
Reusable fields and common wizard controls stay in `components/Common`.
The Hosting step offers only Test hosting for now; Local, BYOC and PlayVia
Hosted are shown but unavailable. The Review step submits the create request
through `useCreateServerSubmission` and opens My Servers after the operation is
accepted; `SaveDraftBar` saves or updates a draft from the Configure, Hosting and
Review steps.
