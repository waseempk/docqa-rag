import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import App from './App'
import '@fontsource-variable/instrument-sans'
import './styles.css'

// Light unless the person chose dark. Set before the first paint.
document.documentElement.dataset.theme = localStorage.getItem('theme') ?? 'light'

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>,
)
