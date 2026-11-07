import tseslint from 'typescript-eslint';
import angular from 'angular-eslint';
import path from 'node:path';
// Dependency direction is checked against resolved project paths, not a fragile count of ../ segments.
const architecture = {
  meta: { type: 'problem', schema: [], messages: { boundary: 'Invalid dependency: {{reason}}.' } },
  create(context) {
    const owner = context.filename.replaceAll('\\', '/');
    function check(node, source) {
      if (typeof source !== 'string') return;
      const target = source.startsWith('.')
        ? path.resolve(path.dirname(owner), source).replaceAll('\\', '/')
        : source;
      let reason;
      if (owner.includes('/core/') && target.includes('/features/'))
        reason = 'core cannot depend on features';
      if (
        (owner.includes('/data-access/') || owner.includes('/services/')) &&
        /\/(pages|components)\//.test(target)
      )
        reason = 'data-access cannot depend on UI';
      if (
        !owner.endsWith('.spec.ts') &&
        owner.includes('/features/') &&
        source.startsWith('aws-amplify')
      )
        reason = 'feature code must use the Cognito service adapter';
      if (
        owner.includes('/features/') &&
        !owner.endsWith('.spec.ts') &&
        target.includes('/pages/') &&
        !owner.includes('/pages/')
      )
        reason = 'reusable code cannot import a route page';
      if (owner.includes('/features/admin/') && target.includes('/features/jobs/pages/'))
        reason = 'admin must use shared job components, not user pages';
      if (reason) context.report({ node, messageId: 'boundary', data: { reason } });
    }
    return {
      ImportDeclaration(node) {
        check(node, node.source.value);
      },
      ExportNamedDeclaration(node) {
        if (node.source) check(node, node.source.value);
      },
      ImportExpression(node) {
        check(node, node.source.value);
      },
    };
  },
};
export default tseslint.config(
  { ignores: ['dist/**', '.angular/**', 'node_modules/**', 'coverage/**'] },
  {
    files: ['src/**/*.ts'],
    extends: [...tseslint.configs.recommended, ...angular.configs.tsRecommended],
    processor: angular.processInlineTemplates,
    plugins: { architecture: { rules: { boundaries: architecture } } },
    rules: {
      'architecture/boundaries': 'error',
      '@typescript-eslint/no-explicit-any': 'error',
      '@typescript-eslint/no-unused-vars': [
        'error',
        { argsIgnorePattern: '^_', varsIgnorePattern: '^_' },
      ],
      '@angular-eslint/prefer-inject': 'off',
      '@angular-eslint/prefer-signals': 'off',
    },
  },
  { files: ['src/**/*.html'], extends: [...angular.configs.templateRecommended], rules: {} },
);
