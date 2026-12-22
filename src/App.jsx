import React, { useRef, useState } from 'react'
import sections from '../shared/form.json'

const fields = sections.flatMap(({ fields }) =>
  fields.flatMap((field) => field.fields ?? field),
)

function isVisible(field, values) {
  if (!field.when) return true

  const value = values[field.when.field]
  return Array.isArray(value) ? value.includes(field.when.value) : value === field.when.value
}

function maxLength(field) {
  if (field.maxLength) return field.maxLength
  if (field.type === 'textarea') return 4000
  if (field.type === 'tel') return 40
  return 254
}

function validateField(field, value) {
  const empty = value == null || value === '' || value === false ||
    (Array.isArray(value) && value.length === 0)

  if (empty) {
    if (!field.required) return
    if (field.type === 'checkbox') return 'Confirm the attestation to submit.'
    if (field.type === 'radio' || field.type === 'multiple') return 'Select an option.'
    return 'Enter a value.'
  }

  if (field.pattern && !new RegExp(`^(?:${field.pattern})$`).test(value)) {
    return field.formatHelp
  }
  if (field.type === 'email' && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value)) {
    return 'Enter a valid email address.'
  }
  if (field.type === 'tel' && (!/^[+0-9() .#xX-]+$/.test(value) ||
    value.replace(/\D/g, '').length < 7)) {
    return 'Enter a valid phone number.'
  }
}

function Field({ field, value, error, onChange }) {
  const { id, label, type, help, formatHelp, options, required } = field
  const description = [help || formatHelp ? `${id}-help` : '', error ? `${id}-error` : '']
    .filter(Boolean).join(' ') || undefined
  const inputProps = {
    id,
    name: id,
    'aria-describedby': description,
    'aria-invalid': error ? true : undefined,
  }

  if (options) {
    return (
      <fieldset className="field wide" id={id} tabIndex={-1}
        aria-describedby={description} aria-invalid={error ? true : undefined}>
        <legend>{label}</legend>
        {help && <p className="field-help" id={`${id}-help`}>{help}</p>}
        <div className="options">
          {options.map((option) => {
            const multiple = type === 'multiple'
            const selected = Array.isArray(value) ? value : []
            return (
              <label key={option} className="option">
                <input
                  type={multiple ? 'checkbox' : 'radio'}
                  name={id}
                  value={option}
                  required={required && !multiple}
                  checked={multiple ? selected.includes(option) : value === option}
                  onChange={() => onChange(id, multiple
                    ? (selected.includes(option) ? selected.filter((item) => item !== option) : [...selected, option])
                    : option)}
                />
                <span>{option}</span>
              </label>
            )
          })}
        </div>
        {error && <p className="field-error" id={`${id}-error`}>{error}</p>}
      </fieldset>
    )
  }

  if (type === 'checkbox') {
    return (
      <div className="field wide attestation">
        <label className="option">
          <input {...inputProps} type="checkbox" required={required}
            checked={value === true} onChange={(event) => onChange(id, event.target.checked)} />
          <span>{label}</span>
        </label>
        {error && <p className="field-error" id={`${id}-error`}>{error}</p>}
      </div>
    )
  }

  const Control = type === 'textarea' ? 'textarea' : 'input'
  return (
    <div className={`field${type === 'textarea' ? ' wide' : ''}`}>
      <label htmlFor={id}>{label}</label>
      <Control
        {...inputProps}
        {...(type === 'textarea' ? { rows: 4 } : { type })}
        required={required}
        inputMode={field.inputMode}
        maxLength={type === 'date' ? undefined : maxLength(field)}
        value={value ?? ''}
        onChange={(event) => onChange(id, event.target.value)}
      />
      {formatHelp && <p className="field-help" id={`${id}-help`}>{formatHelp}</p>}
      {error && <p className="field-error" id={`${id}-error`}>{error}</p>}
    </div>
  )
}

export default function App() {
  const [values, setValues] = useState({})
  const [errors, setErrors] = useState({})
  const [failure, setFailure] = useState('')
  const [submitting, setSubmitting] = useState(false)
  const [succeeded, setSucceeded] = useState(false)
  const inFlight = useRef(false)
  const errorSummary = useRef(null)
  const successHeading = useRef(null)

  function change(id, value) {
    setValues((current) => ({ ...current, [id]: value }))
    setErrors((current) => {
      const next = { ...current }
      delete next[id]
      for (const field of fields) {
        if (field.when?.field === id && !isVisible(field, { [id]: value })) delete next[field.id]
      }
      return next
    })
  }

  function reportErrors(nextErrors) {
    setErrors(nextErrors)
    requestAnimationFrame(() => errorSummary.current?.focus())
  }

  function focusField(event, id) {
    event.preventDefault()
    const target = document.getElementById(id)
    const control = target?.querySelector('input') ?? target
    control?.focus()
  }

  async function submit(event) {
    event.preventDefault()
    if (inFlight.current) return
    setFailure('')
    const payload = {}
    const nextErrors = {}

    for (const field of fields) {
      if (!isVisible(field, values)) continue

      const raw = values[field.id]
      const value = typeof raw === 'string' ? raw.trim() : raw
      if (value !== undefined) payload[field.id] = value
      const error = validateField(field, value)
      if (error) nextErrors[field.id] = error
    }

    if (Object.keys(nextErrors).length) {
      reportErrors(nextErrors)
      return
    }

    setErrors({})
    inFlight.current = true
    setSubmitting(true)
    try {
      const response = await fetch('/api/submissions', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(payload),
      })

      if (response.status === 400) {
        const problem = await response.json()
        if (problem.errors && Object.keys(problem.errors).length) {
          const validationErrors = Object.fromEntries(
            Object.entries(problem.errors)
              .filter(([id]) => fields.some((field) => field.id === id))
              .map(([id, messages]) => [id, messages[0]]),
          )
          if (Object.keys(validationErrors).length) {
            reportErrors(validationErrors)
            return
          }
        }
      }

      if (response.status !== 201) throw new Error('Submission failed')

      setValues({})
      setSucceeded(true)
      requestAnimationFrame(() => successHeading.current?.focus())
    } catch {
      setFailure('We couldn’t save your request. Your answers are still here. Please try again.')
    } finally {
      inFlight.current = false
      setSubmitting(false)
    }
  }

  function renderField(field) {
    if (field.fields) {
      const visible = field.fields.filter((item) => isVisible(item, values))
      if (!visible.length) return null
      return (
        <div className="field-subgroup wide" key={field.title}>
          <h3>{field.title}</h3>
          <div className="field-grid">{visible.map(renderField)}</div>
        </div>
      )
    }

    if (!isVisible(field, values)) return null
    return <Field key={field.id} field={field} value={values[field.id]}
      error={errors[field.id]} onChange={change} />
  }

  return (
    <>
      <header className="site-header">
        <div className="site-header-inner">Provider Access FHIR API</div>
      </header>

      <main className="page">
        <div className="page-heading">
          <h1>Provider Request Form</h1>
          <p>Request Provider Access FHIR API access for your organization.</p>
        </div>

        {succeeded ? (
          <section className="card success">
            <h2 ref={successHeading} tabIndex={-1}>Request submitted</h2>
            <p>Your Provider Access FHIR API request has been received.</p>
          </section>
        ) : (
          <div className="page-layout">
            <nav className="section-nav" aria-label="Form sections">
              <ul>{sections.map(({ id, title }) => <li key={id}><a href={`#${id}`}>{title}</a></li>)}</ul>
            </nav>
            <form onSubmit={submit} noValidate>
              {Object.keys(errors).length > 0 && (
                <div className="error-summary" ref={errorSummary} tabIndex={-1} aria-labelledby="error-heading">
                  <h2 id="error-heading">Check the highlighted fields</h2>
                  <ul>{fields.filter(({ id }) => errors[id]).map(({ id, label }) => (
                    <li key={id}><a href={`#${id}`} onClick={(event) => focusField(event, id)}>
                      {label} <span>– {errors[id]}</span>
                    </a></li>
                  ))}</ul>
                </div>
              )}

              <fieldset className="form-fields" disabled={submitting}>
                {sections.map(({ id, title, description, fields: sectionFields, statements }) => (
                  <section className="card" key={id} id={id} aria-labelledby={`${id}-heading`}>
                    <h2 id={`${id}-heading`}>{title}</h2>
                    {description && <p className="section-description">{description}</p>}
                    {statements && <ul className="statements">{statements.map((statement) =>
                      <li key={statement}>{statement}</li>)}</ul>}
                    <div className="field-grid">{sectionFields.map(renderField)}</div>
                  </section>
                ))}
              </fieldset>

              {failure && <p className="submit-error" role="alert">{failure}</p>}
              <button type="submit" disabled={submitting}>
                {submitting ? 'Submitting…' : 'Submit request'}
              </button>
            </form>
          </div>
        )}
      </main>
    </>
  )
}
