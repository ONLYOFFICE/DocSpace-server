ARG OPENSEARCH_VERSION
FROM opensearchproject/opensearch:${OPENSEARCH_VERSION}

RUN /usr/share/opensearch/bin/opensearch-plugin install --batch ingest-attachment

# A space-separated list, dependents first; empty keeps every plugin of the distribution
ARG REMOVE_PLUGINS=""
RUN for plugin in ${REMOVE_PLUGINS}; do /usr/share/opensearch/bin/opensearch-plugin remove "$plugin" || exit 1; done
