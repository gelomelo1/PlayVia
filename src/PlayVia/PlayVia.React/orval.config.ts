const openApiUrl =
  process.env.PLAYVIA_OPENAPI_URL ?? 'http://localhost:8080/openapi/v1.json'

export default {
  playvia: {
    input: {
      target: openApiUrl,
    },
    output: {
      clean: true,
      mode: 'tags-split',
      target: './src/api/generated',
      schemas: './src/api/generated/models',
      client: 'react-query',
      httpClient: 'axios',
      override: {
        mutator: {
          path: './src/api/axios-client.ts',
          name: 'customInstance',
        },
      },
    },
  },
}
